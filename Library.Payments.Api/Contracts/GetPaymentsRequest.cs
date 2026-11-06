using System.ComponentModel.DataAnnotations;

namespace Library.Payments.Api.Contracts;

// Фильтры и ограничения постраничного просмотра платежей.
public class GetPaymentsRequest
{
    public Guid? ReaderId { get; set; }
    public Guid? FineId { get; set; }
    [Range(1, 1000000)] public int Page { get; set; } = 1;
    [Range(1, 100)] public int PageSize { get; set; } = 20;
}
