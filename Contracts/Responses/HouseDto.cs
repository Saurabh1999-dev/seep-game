namespace SeepGame.Contracts.Responses
{
    public class HouseDto
    {
        public int Value { get; set; }
        public CardDto[] Cards { get; set; } = System.Array.Empty<CardDto>();
        public int[] Owners { get; set; } = System.Array.Empty<int>();


        public int[] Contributors { get; set; } = [];
    }
}
