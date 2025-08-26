using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Requests;
using SeepGame.Contracts.Responses;
using SeepGame.Models;
using Microsoft.Extensions.Logging;

namespace SeepGame.Services
{
    public class HandService : IHandService
    {
        private readonly IGameRepository _gameRepo;
        private readonly IBidSnapshotStore _bidStore;
        private readonly IHandSnapshotStore _handStore;
        private readonly IDeckService _deckService;
        private readonly ILogger<HandService> _logger;
        private readonly ICaptureValidationService _captureValidator;
        private readonly ISweepDetectionService _sweepDetector;
        private readonly IHouseManagementService _houseManager;
        private readonly IScoringService _scoringService;
        private readonly IPlayerScoreTrackingService _scoreTracker;
        private readonly IMatchStateStore _matchStore;

        public HandService(
            IGameRepository gameRepo,
            IBidSnapshotStore bidStore,
            IHandSnapshotStore handStore,
            IDeckService deckService,
            ILogger<HandService> logger,
            ISweepDetectionService sweepDetector,
            ICaptureValidationService captureValidator,
            IHouseManagementService houseManager,
            IScoringService scoringService,
            IPlayerScoreTrackingService scoreTracker,
            IMatchStateStore matchStore)
        {
            _gameRepo = gameRepo;
            _bidStore = bidStore;
            _handStore = handStore;
            _deckService = deckService;
            _logger = logger;
            _captureValidator = captureValidator;
            _sweepDetector = sweepDetector;
            _houseManager = houseManager;
            _scoringService = scoringService;
            _scoreTracker = scoreTracker;
            _matchStore = matchStore;
        }

        public async Task<HandSnapshot?> StartAfterBidAsync(Guid gameId, CancellationToken ct)
        {
            try
            {
                // Get placed bid
                var placedBid = await _bidStore.GetPlacedBidAsync(gameId, ct);
                if (placedBid == null)
                {
                    _logger.LogWarning("No placed bid found for game {GameId}", gameId);
                    return null;
                }

                // Get game for seed
                var game = await _gameRepo.GetAsync(gameId, ct);
                if (game == null)
                {
                    _logger.LogWarning("Game {GameId} not found", gameId);
                    return null;
                }

                // Get original bid state for shuffle info
                var bidState = await _bidStore.GetLatestAsync(gameId, ct);
                if (bidState == null) return null;

                if (bidState.BidderCards.Any(x => x.Value == placedBid.Value))
                {
                    _logger.LogInformation("Starting hand for game {GameId} after bid {BidValue}",
                        gameId, placedBid.Value);

                    // Create full shuffled deck
                    var deck = _deckService.CreateStandardDeck();
                    var shuffledDeck = _deckService.ShuffleDeck(deck, game.Seed,
                        placedBid.HandNumber, bidState.ShuffleAttempt);

                    // Deal initial cards (partial dealing - 4 cards each + 4 table)
                    var hands = DealPartialHands(shuffledDeck, placedBid.BidderSeat);
                    var tableCards = shuffledDeck.Skip(16).Take(4).ToArray(); // Cards 16-19 go to table

                    // Create hand snapshot
                    var snapshot = new HandSnapshot
                    {
                        GameId = gameId,
                        HandNumber = placedBid.HandNumber,
                        DealerSeat = placedBid.DealerSeat,
                        TurnSeat = placedBid.BidderSeat, // Bidder plays first
                        Hands = hands.Select(h => h.ToCardDtoArray()).ToArray(),
                        FloorLoose = tableCards.ToCardDtoArray(),
                        Houses = Array.Empty<HouseDto>(),
                        CreatedAt = DateTime.UtcNow,
                        HandPhase = HandPhase.Partial,
                        DealingCompleted = false,
                        ChaalCount = new int[] { 0, 0, 0, 0 },
                        IsBot = new bool[] { false, true, true, true }, // Player 0 is human, others are bots
                        ChaalPhaseComplete = false
                    };

                    // Store snapshot
                    await _handStore.StoreAsync(snapshot, ct);

                    _logger.LogInformation("Hand started for game {GameId}, turn seat {TurnSeat}",
                        gameId, snapshot.TurnSeat);

                    return snapshot;
                }
                throw new InvalidOperationException($"Invalid bid: Select the number you have in your hand");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to start hand for game {GameId}", gameId);
                throw;
            }
        }

        public async Task<HandSnapshot?> GetLatestAsync(Guid gameId, CancellationToken ct)
        {
            try
            {
                return await _handStore.GetLatestAsync(gameId, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to get latest hand for game {GameId}", gameId);
                throw;
            }
        }

        public async Task<PlayActionResult?> PlayAsync(Guid gameId, PlayActionRequest request, CancellationToken ct)
        {
            try
            {
                // Get current hand state
                var currentSnap = await GetLatestAsync(gameId, ct);
                if (currentSnap == null)
                {
                    _logger.LogWarning("No hand found for game {GameId}", gameId);
                    return null;
                }

                _logger.LogInformation("Processing {ActionType} action for game {GameId}, seat {Seat}",
                    request.Type, gameId, request.Seat);

                // Validate turn
                if (currentSnap.TurnSeat != request.Seat)
                {
                    throw new InvalidOperationException($"Not seat {request.Seat}'s turn. Current turn: {currentSnap.TurnSeat}");
                }

                // Validate player has the card
                var playerHand = currentSnap.Hands[request.Seat].ToSeepCardArray();
                var playedCard = request.Card.ToSeepCard();

                if (!playerHand.Any(c => CardMatches(c, playedCard)))
                {
                    throw new InvalidOperationException("Player does not have the specified card");
                }

                HandSnapshot newSnapshot;

                // Check if this is a house capture attempt
                if (request.Type == "Capture" && IsHouseCaptureAttempt(request, currentSnap))
                {
                    // House capture attempt by anyone with the right value
                    var targetHouse = currentSnap.Houses.FirstOrDefault(h => h.Value == request.Card.ToSeepCard().CaptureValue);
                    if (targetHouse != null)
                        newSnapshot = ProcessHouseCapture(currentSnap, request, targetHouse);
                    else
                        newSnapshot = await ProcessCapture(currentSnap, request);
                }
                else
                {
                    newSnapshot = request.Type switch
                    {
                        "Throw" => ProcessThrow(currentSnap, request),
                        "Capture" => await ProcessCapture(currentSnap, request),
                        "House" => ProcessHouse(currentSnap, request),
                        "HouseAdd" => ProcessHouseAdd(currentSnap, request),
                        _ => throw new ArgumentException($"Unknown action type: {request.Type}")
                    };
                }

                // Advance turn
                newSnapshot.TurnSeat = GetNextSeat(newSnapshot.TurnSeat);

                // Update chaal count if in partial phase
                if (newSnapshot.HandPhase == HandPhase.Partial)
                {
                    newSnapshot.ChaalCount[request.Seat]++;
                }
                if (IsHandOver(newSnapshot))
                {
                    await ResolveEndOfHandAsync(gameId, newSnapshot, ct);
                }
                // Store updated snapshot
                await _handStore.StoreAsync(newSnapshot, ct);

                _logger.LogInformation("Action {ActionType} processed successfully for game {GameId}",
                    request.Type, gameId);

                return new PlayActionResult
                {
                    Snapshot = newSnapshot,
                    Message = $"{request.Type} action completed successfully"
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to process action for game {GameId}", gameId);
                throw;
            }
        }


        private bool IsHouseCaptureAttempt(PlayActionRequest request, HandSnapshot snapshot)
        {
            // If player is trying to capture and has houses, check if targeting own house
            var playerHouses = _houseManager.GetPlayerHouses(snapshot.Houses, request.Seat);
            var handCard = request.Card.ToSeepCard();

            return playerHouses.Any(h => h.Value == handCard.CaptureValue);
        }

        private HouseDto? FindTargetHouse(PlayActionRequest request, HandSnapshot snapshot)
        {
            var playerHouses = _houseManager.GetPlayerHouses(snapshot.Houses, request.Seat);
            var handCard = request.Card.ToSeepCard();

            return playerHouses.FirstOrDefault(h => h.Value == handCard.CaptureValue);
        }

        public async Task StoreAsync(HandSnapshot snapshot, CancellationToken ct)
        {
            await _handStore.StoreAsync(snapshot, ct);
        }

        // Method to complete dealing after chaal phase
        public async Task<HandSnapshot?> CompleteAfterChaalAsync(Guid gameId, CancellationToken ct)
        {
            try
            {
                var currentSnap = await GetLatestAsync(gameId, ct);
                if (currentSnap == null) return null;
                if (currentSnap.HandPhase != HandPhase.Partial ||
                    currentSnap.ChaalCount?.Any(c => c != 1) == true)
                {
                    return currentSnap;
                }

                _logger.LogInformation("Completing dealing after chaal for game {GameId}", gameId);

                var game = await _gameRepo.GetAsync(gameId, ct);
                var bidState = await _bidStore.GetLatestAsync(gameId, ct);
                if (game == null || bidState == null) return currentSnap;
                var deck = _deckService.CreateStandardDeck();
                var shuffledDeck = _deckService.ShuffleDeck(deck, game.Seed,
                    currentSnap.HandNumber, bidState.ShuffleAttempt);
                var completedHands = CompleteHandDealing(shuffledDeck, currentSnap);

                var newSnapshot = new HandSnapshot
                {
                    GameId = currentSnap.GameId,
                    HandNumber = currentSnap.HandNumber,
                    DealerSeat = currentSnap.DealerSeat,
                    TurnSeat = currentSnap.TurnSeat,
                    Hands = completedHands.Select(h => h.ToCardDtoArray()).ToArray(),
                    FloorLoose = currentSnap.FloorLoose,
                    Houses = currentSnap.Houses,
                    CreatedAt = DateTime.UtcNow,
                    HandPhase = HandPhase.Full,
                    DealingCompleted = true,
                    ChaalCount = currentSnap.ChaalCount,
                    IsBot = currentSnap.IsBot,
                    ChaalPhaseComplete = true
                };

                await _handStore.StoreAsync(newSnapshot, ct);
                return newSnapshot;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to complete dealing for game {GameId}", gameId);
                throw;
            }
        }

        #region Private Helper Methods

        private List<SeepCard>[] DealPartialHands(List<SeepCard> shuffledDeck, int bidderSeat)
        {
            // FIXED: Create an array of 4 Lists, not a single List
            var hands = new List<SeepCard>[4];
            for (int i = 0; i < 4; i++)
            {
                hands[i] = new List<SeepCard>();
            }

            // Deal 4 cards to each player
            // Bidder already has 4 cards, so they get cards 0-3
            // Other players get cards 4-15
            int cardIndex = 0;

            // Bidder gets first 4 cards (already dealt during bid)
            for (int i = 0; i < 4; i++)
            {
                hands[bidderSeat].Add(shuffledDeck[cardIndex++]);
            }

            // Deal 4 cards to each other player
            for (int seat = 0; seat < 4; seat++)
            {
                if (seat == bidderSeat) continue; // Skip bidder

                for (int i = 0; i < 4; i++)
                {
                    hands[seat].Add(shuffledDeck[cardIndex++]);
                }
            }

            return hands;
        }


        private List<SeepCard>[] CompleteHandDealing(List<SeepCard> shuffledDeck, HandSnapshot currentSnap)
        {
            // Convert current hands back to SeepCard format
            var hands = currentSnap.Hands.Select(h => h.ToSeepCardArray().ToList()).ToArray();

            // Deal remaining cards to reach 11 cards each
            // Cards 20-51 are available for additional dealing
            int cardIndex = 20;

            for (int round = 4; round < 11; round++) // Rounds 5-11 (0-indexed: 4-10)
            {
                for (int seat = 0; seat < 4; seat++)
                {
                    if (cardIndex < shuffledDeck.Count)
                    {
                        hands[seat].Add(shuffledDeck[cardIndex++]);
                    }
                }
            }

            return hands;
        }

        private HandSnapshot ProcessThrow(HandSnapshot currentSnap, PlayActionRequest request)
        {
            var newSnapshot = CloneSnapshot(currentSnap);

            // Remove card from player's hand
            var playerHand = newSnapshot.Hands[request.Seat].ToList();
            var cardToRemove = playerHand.FirstOrDefault(c => CardMatches(c.ToSeepCard(), request.Card.ToSeepCard()));
            if (cardToRemove != null)
            {
                playerHand.Remove(cardToRemove);
                newSnapshot.Hands[request.Seat] = playerHand.ToArray();
            }

            // Add card to floor
            var floorCards = newSnapshot.FloorLoose.ToList();
            floorCards.Add(request.Card);
            newSnapshot.FloorLoose = floorCards.ToArray();

            return newSnapshot;
        }

        private async Task<HandSnapshot> ProcessCapture(HandSnapshot currentSnap, PlayActionRequest request)
        {
            var newSnapshot = CloneSnapshot(currentSnap);

            // Convert to SeepCard for validation
            var handCard = request.Card.ToSeepCard();
            var tableCards = (request.TablePick ?? Array.Empty<CardDto>()).ToSeepCardArray();
            var allTableCards = currentSnap.FloorLoose.ToSeepCardArray();

            // Validate capture using enhanced validation service
            var captureResult = _captureValidator.ValidateCapture(handCard, tableCards);
            if (!captureResult.IsValid)
            {
                throw new InvalidOperationException($"Invalid capture attempt: {captureResult.Reason}");
            }

            _logger.LogInformation("Valid capture: {Reason}", captureResult.Reason);

            // Remove card from player's hand
            var playerHand = newSnapshot.Hands[request.Seat].ToList();
            var cardToRemove = playerHand.FirstOrDefault(c => CardMatches(c.ToSeepCard(), handCard));
            if (cardToRemove != null)
            {
                playerHand.Remove(cardToRemove);
                newSnapshot.Hands[request.Seat] = playerHand.ToArray();
            }

            // Remove captured cards from floor
            var floorCards = newSnapshot.FloorLoose.ToList();
            foreach (var capturedCard in tableCards)
            {
                var cardOnFloor = floorCards.FirstOrDefault(c => CardMatches(c.ToSeepCard(), capturedCard));
                if (cardOnFloor != null)
                {
                    floorCards.Remove(cardOnFloor);
                }
            }
            newSnapshot.FloorLoose = floorCards.ToArray();

            // Check for sweep
            var sweepResult = _sweepDetector.CheckForSweep(
                tableCards,
                allTableCards,
                IsFirstPlay(currentSnap),
                IsLastPlay(currentSnap));

            // Store captured cards for scoring
            var allCapturedCards = new List<SeepCard> { handCard };
            allCapturedCards.AddRange(tableCards);
            await _scoreTracker.StorePlayerCaptureAsync(currentSnap.GameId, request.Seat, allCapturedCards, CancellationToken.None);
            // Store sweep if it occurred
            if (sweepResult.IsSweep)
            {
                _logger.LogInformation("Sweep detected! Type: {SweepType}, Bonus: {Bonus}",
                    sweepResult.SweepType, sweepResult.BonusPoints);

                await _scoreTracker.StoreSweepAsync(currentSnap.GameId, request.Seat, sweepResult, CancellationToken.None);
            }

            var match = await _matchStore.GetAsync(currentSnap.GameId, CancellationToken.None) ??
               new MatchState { GameId = currentSnap.GameId };
            match.LastCaptureSeat = request.Seat;
            await _matchStore.StoreAsync(match, CancellationToken.None);

            return newSnapshot;
        }

        private bool IsFirstPlay(HandSnapshot snapshot)
        {
            return snapshot.ChaalCount?.All(c => c == 0) ?? true;
        }

        private bool IsLastPlay(HandSnapshot snapshot)
        {
            return false;
        }
        private HandSnapshot ProcessHouse(HandSnapshot currentSnap, PlayActionRequest request)
        {
            var placedBid = _bidStore.GetPlacedBidAsync(currentSnap.GameId, CancellationToken.None).Result
                            ?? throw new InvalidOperationException("Cannot create house without bid information");

            var newSnapshot = CloneSnapshot(currentSnap);

            // Disallow if house of this value already exists
            if (newSnapshot.Houses.Any(h => h.Value == placedBid.Value))
            {
                throw new InvalidOperationException($"House of value {placedBid.Value} already exists. Add to that house instead.");
            }

            var handCard = request.Card.ToSeepCard();
            var tableCards = (request.TablePick ?? Array.Empty<CardDto>()).ToSeepCardArray();

            var houseResult = _houseManager.CreateHouse(handCard, tableCards, placedBid.Value, request.Seat);
            if (!houseResult.IsValid) throw new InvalidOperationException($"Invalid house formation: {houseResult.Reason}");

            // Remove hand card
            var playerHand = newSnapshot.Hands[request.Seat].ToList();
            var cardToRemove = playerHand.FirstOrDefault(c => CardMatches(c.ToSeepCard(), handCard));
            if (cardToRemove != null)
            {
                playerHand.Remove(cardToRemove);
                newSnapshot.Hands[request.Seat] = playerHand.ToArray();
            }

            // Remove picked table cards
            var floorCards = newSnapshot.FloorLoose.ToList();
            foreach (var tc in tableCards)
            {
                var cardOnFloor = floorCards.FirstOrDefault(c => CardMatches(c.ToSeepCard(), tc));
                if (cardOnFloor != null) floorCards.Remove(cardOnFloor);
            }
            newSnapshot.FloorLoose = floorCards.ToArray();

            // Add house
            var houses = newSnapshot.Houses.ToList();
            houses.Add(houseResult.House!);
            newSnapshot.Houses = houses.ToArray();

            return newSnapshot;
        }
        private async Task<HandSnapshot> ProcessHouseCaptureAsync(HandSnapshot currentSnap, PlayActionRequest request, HouseDto targetHouse)
        {
            var newSnapshot = CloneSnapshot(currentSnap);
            var handCard = request.Card.ToSeepCard();

            // Validate house capture
            var captureResult = _houseManager.CaptureHouse(handCard, targetHouse, request.Seat);
            if (!captureResult.IsValid)
            {
                throw new InvalidOperationException($"Invalid house capture: {captureResult.Reason}");
            }

            _logger.LogInformation("House capture: {Reason}", captureResult.Reason);

            // Remove card from player's hand
            var playerHand = newSnapshot.Hands[request.Seat].ToList();
            var cardToRemove = playerHand.FirstOrDefault(c => CardMatches(c.ToSeepCard(), handCard));
            if (cardToRemove != null)
            {
                playerHand.Remove(cardToRemove);
                newSnapshot.Hands[request.Seat] = playerHand.ToArray();
            }

            // Remove house from houses array
            var houses = newSnapshot.Houses.ToList();
            houses.Remove(targetHouse);
            newSnapshot.Houses = houses.ToArray();

            var houseCapturedCards = new List<SeepCard> { handCard };
            houseCapturedCards.AddRange(targetHouse.Cards.ToSeepCardArray());
            await _scoreTracker.StorePlayerCaptureAsync(currentSnap.GameId, request.Seat, houseCapturedCards, CancellationToken.None);

            // Track last capture seat
            var match = await _matchStore.GetAsync(currentSnap.GameId, CancellationToken.None) ??
                       new MatchState { GameId = currentSnap.GameId };
            match.LastCaptureSeat = request.Seat;
            await _matchStore.StoreAsync(match, CancellationToken.None);

            return newSnapshot;

            return newSnapshot;
        }

        private static HandSnapshot CloneSnapshot(HandSnapshot original)
        {
            return new HandSnapshot
            {
                GameId = original.GameId,
                HandNumber = original.HandNumber,
                DealerSeat = original.DealerSeat,
                TurnSeat = original.TurnSeat,
                Hands = original.Hands.Select(h => h.ToArray()).ToArray(),
                FloorLoose = original.FloorLoose.ToArray(),
                Houses = original.Houses.ToArray(),
                CreatedAt = DateTime.UtcNow,
                HandPhase = original.HandPhase,
                DealingCompleted = original.DealingCompleted,
                ChaalCount = original.ChaalCount?.ToArray() ?? [],
                IsBot = original.IsBot?.ToArray() ?? [],
                ChaalPhaseComplete = original.ChaalPhaseComplete
            };
        }

        private static bool CardMatches(SeepCard card1, SeepCard card2)
        {
            return card1.Suit.Equals(card2.Suit, StringComparison.OrdinalIgnoreCase) &&
                   card1.Rank.Equals(card2.Rank, StringComparison.OrdinalIgnoreCase) &&
                   card1.CaptureValue == card2.CaptureValue;
        }

        private static int GetNextSeat(int currentSeat)
        {
            return (currentSeat + 1) % 4;
        }


        private bool IsHandOver(HandSnapshot snap)
        {
            // Hand is over when all players have empty hands and in Full phase
            if (snap.HandPhase != HandPhase.Full) return false;

            return snap.Hands.All(h => (h?.Length ?? 0) == 0);
        }

        private async Task ResolveEndOfHandAsync(Guid gameId, HandSnapshot snap, CancellationToken ct)
        {
            try
            {
                _logger.LogInformation("Resolving end of hand for game {GameId}", gameId);

                var match = await _matchStore.GetAsync(gameId, ct) ??
                           new MatchState { GameId = gameId, CurrentHandNumber = snap.HandNumber };

                // Award remaining loose cards to last capture seat (no sweep bonus)
                if ((snap.FloorLoose?.Length ?? 0) > 0 && match.LastCaptureSeat is int seat && seat >= 0 && seat <= 3)
                {
                    var looseCards = snap.FloorLoose.ToSeepCardArray();
                    await _scoreTracker.StorePlayerCaptureAsync(gameId, seat, looseCards, ct);

                    _logger.LogInformation("Awarded {CardCount} remaining cards to seat {Seat} (last capture)",
                        looseCards.Length, seat);
                }

                // Compute partnership score for this hand
                var handPartnership = await _scoreTracker.CalculateCurrentScoreAsync(gameId, ct);

                // Accumulate to match totals
                match.Team1Total += handPartnership.Team1Total;
                match.Team2Total += handPartnership.Team2Total;

                _logger.LogInformation("Hand {HandNumber} complete - Team1: +{Team1Hand} (total: {Team1Total}), Team2: +{Team2Hand} (total: {Team2Total})",
                    match.CurrentHandNumber, handPartnership.Team1Total, match.Team1Total,
                    handPartnership.Team2Total, match.Team2Total);

                // Check game completion (100+ point lead)
                var overallScore = new PartnershipScore
                {
                    Team1Score = new ScoreCalculationResult { TotalScore = match.Team1Total },
                    Team2Score = new ScoreCalculationResult { TotalScore = match.Team2Total },
                    Team1Total = match.Team1Total,
                    Team2Total = match.Team2Total,
                    ScoreDifference = Math.Abs(match.Team1Total - match.Team2Total),
                    WinningTeam = match.Team1Total > match.Team2Total ? 1 : (match.Team2Total > match.Team1Total ? 2 : 0),
                    IsTie = match.Team1Total == match.Team2Total
                };

                var gameCompletion = _scoringService.CheckGameCompletion(overallScore, 100);
                if (gameCompletion.IsGameComplete)
                {
                    match.IsGameComplete = true;
                    match.WinningTeam = gameCompletion.WinningTeam;
                    match.CompletedAt = DateTime.UtcNow;

                    _logger.LogInformation("Game {GameId} complete! Team {WinningTeam} wins with {Margin} point lead",
                        gameId, match.WinningTeam, overallScore.ScoreDifference);
                }

                await _matchStore.StoreAsync(match, ct);

                // Reset per-hand score tracking for next hand
                await _scoreTracker.ResetGameScoreAsync(gameId, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to resolve end of hand for game {GameId}", gameId);
                throw;
            }
        }

        public async Task<MatchState?> GetMatchStateAsync(Guid gameId, CancellationToken ct)
        {
            return await _matchStore.GetAsync(gameId, ct);
        }


        private HandSnapshot ProcessHouseCapture(HandSnapshot currentSnap, PlayActionRequest request, HouseDto targetHouse)
        {
            var newSnapshot = CloneSnapshot(currentSnap);
            var handCard = request.Card.ToSeepCard();

            var captureResult = _houseManager.CaptureHouse(handCard, targetHouse, request.Seat);
            if (!captureResult.IsValid) throw new InvalidOperationException($"Invalid house capture: {captureResult.Reason}");

            // Remove hand card
            var playerHand = newSnapshot.Hands[request.Seat].ToList();
            var cardToRemove = playerHand.FirstOrDefault(c => CardMatches(c.ToSeepCard(), handCard));
            if (cardToRemove != null)
            {
                playerHand.Remove(cardToRemove);
                newSnapshot.Hands[request.Seat] = playerHand.ToArray();
            }

            // Remove house from table
            var houses = newSnapshot.Houses.ToList();
            houses.Remove(targetHouse);
            newSnapshot.Houses = houses.ToArray();

            // Store captured house cards for scoring
            var captured = new List<SeepCard> { handCard };
            captured.AddRange(targetHouse.Cards.Select(c => c.ToSeepCard()));
            _ = _scoreTracker.StorePlayerCaptureAsync(currentSnap.GameId, request.Seat, captured, CancellationToken.None);

            return newSnapshot;
        }


        private HandSnapshot ProcessHouseAdd(HandSnapshot currentSnap, PlayActionRequest request)
        {
            var newSnapshot = CloneSnapshot(currentSnap);
            var handCard = request.Card.ToSeepCard();

            // Find existing house with same value
            var targetHouse = newSnapshot.Houses.FirstOrDefault(h => h.Value == handCard.CaptureValue);
            if (targetHouse == null)
            {
                throw new InvalidOperationException($"No house of value {handCard.CaptureValue} exists to add to.");
            }

            // Validate add
            var addResult = _houseManager.AddToHouse(handCard, targetHouse, request.Seat);
            if (!addResult.IsValid)
            {
                throw new InvalidOperationException(addResult.Reason);
            }

            // Remove card from player's hand
            var playerHand = newSnapshot.Hands[request.Seat].ToList();
            var cardToRemove = playerHand.FirstOrDefault(c => CardMatches(c.ToSeepCard(), handCard));
            if (cardToRemove == null) throw new InvalidOperationException("Player does not have the specified card");
            playerHand.Remove(cardToRemove);
            newSnapshot.Hands[request.Seat] = playerHand.ToArray();

            // Replace the house with updated one
            var houses = newSnapshot.Houses.ToList();
            var idx = houses.FindIndex(h => h.Value == targetHouse.Value);
            houses[idx] = addResult.UpdatedHouse!;
            newSnapshot.Houses = houses.ToArray();

            return newSnapshot;
        }

        #endregion
    }
}