namespace Library.Fines.Api.Models.Responses
{
    public class ReaderDebtResponse
    {
        public Guid ReaderId { get; set; }

        public int UnpaidCount { get; set; }

        public decimal TotalAmount { get; set; }
    }
}
