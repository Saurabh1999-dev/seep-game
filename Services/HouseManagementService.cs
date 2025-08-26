// SeepGame/Services/HouseManagementService.cs
using SeepGame.Contracts.Interfaces;
using SeepGame.Contracts.Responses;
using SeepGame.Models;

namespace SeepGame.Services
{
    public class HouseManagementService : IHouseManagementService
    {
        public HouseResult CreateHouse(SeepCard handCard, SeepCard[] tableCards, int bidValue, int seat)
        {
            var sum = handCard.CaptureValue + tableCards.Sum(c => c.CaptureValue);
            if (sum != bidValue)
            {
                return new HouseResult(false, $"House must total {bidValue}, but got {sum}.", null);
            }
            var cards = new List<CardDto> { handCard.ToCardDto() };
            cards.AddRange(tableCards.Select(c => c.ToCardDto()));

            var house = new HouseDto
            {
                Value = bidValue,
                Cards = cards.ToArray(),
                Contributors = new[] { seat }
            };

            return new HouseResult(true, "House created.", house);
        }
        public HouseAddResult AddToHouse(SeepCard handCard, HouseDto existingHouse, int seat)
        {
            if (handCard.CaptureValue != existingHouse.Value)
            {
                return new HouseAddResult(false, $"Need a card of value {existingHouse.Value} to add to this house.", null);
            }

            var updated = new HouseDto
            {
                Value = existingHouse.Value,
                Cards = existingHouse.Cards.Concat(new[] { handCard.ToCardDto() }).ToArray(),
                Contributors = existingHouse.Contributors
                    .Concat(new[] { seat })
                    .Distinct()
                    .ToArray()
            };

            return new HouseAddResult(true, "Added to house.", updated);
        }
        public HouseCaptureResult CaptureHouse(SeepCard handCard, HouseDto house, int seat)
        {
            if (handCard.CaptureValue != house.Value)
            {
                return new HouseCaptureResult(false, $"Need a {house.Value} to capture this house.");
            }

            return new HouseCaptureResult(true, "House captured.");
        }

        public HouseDto[] GetPlayerHouses(HouseDto[] houses, int seat)
        {
            return houses.Where(h => (h.Contributors ?? Array.Empty<int>()).Contains(seat)).ToArray();
        }
    }
}
