using Library.Fines.Api.Models.Enums;

namespace Library.Fines.Api.Models.DbModels
{
    public class Fine
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        public Guid ReaderId { get; set; }

        public Guid LoanId { get; set; }
        public Guid? SettlementPaymentId { get; set; }

        public decimal Amount { get; set; }

        public string Reason { get; set; } = string.Empty;

        public FineStatus Status { get; set; } = FineStatus.Unpaid;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? PaidAtUtc { get; set; }
    }
}
