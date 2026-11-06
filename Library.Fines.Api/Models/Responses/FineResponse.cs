namespace Library.Fines.Api.Models.Responses
{
    public class FineResponse
    {
        public Guid Id { get; set; }

        public Guid ReaderId { get; set; }

        public Guid LoanId { get; set; }
        public Guid? SettlementPaymentId { get; set; }

        public decimal Amount { get; set; }

        public string Reason { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public DateTime CreatedAtUtc { get; set; }
        public DateTime? PaidAtUtc { get; set; }
    }
}
