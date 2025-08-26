using SeepGame.Contracts.Responses;
using SeepGame.Models;
using SeepGame.Services;

namespace SeepGame.Contracts.Interfaces
{
    public interface IHouseManagementService
    {
        HouseResult CreateHouse(SeepCard handCard, SeepCard[] tableCards, int bidValue, int seat);
        HouseAddResult AddToHouse(SeepCard handCard, HouseDto existingHouse, int seat);
        HouseCaptureResult CaptureHouse(SeepCard handCard, HouseDto house, int seat);
        HouseDto[] GetPlayerHouses(HouseDto[] houses, int seat);
    }

    public record HouseResult(bool IsValid, string Reason, HouseDto? House);
    public record HouseAddResult(bool IsValid, string Reason, HouseDto? UpdatedHouse);
    public record HouseCaptureResult(bool IsValid, string Reason);
}
