using Library.Fines.Api.Models.Enums;
using System.ComponentModel.DataAnnotations;

namespace Library.Fines.Api.Contracts
{
    public class GetFinesRequest
    {
        public Guid? ReaderId { get; set; }

        [EnumDataType(typeof(FineStatus))]
        public FineStatus? Status { get; set; }

        [Range(1, 1_000_000)]
        public int Page { get; set; } = 1;

        [Range(1, 100)]
        public int PageSize { get; set; } = 20;
    }
}
