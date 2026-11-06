using System.ComponentModel.DataAnnotations;
namespace Library.Logging.Api.Contracts
{
    public class CreateLogRequest
    {
        public Guid Id
        {
            get; set;
        }
        [Required, StringLength(100)] public string Service { get; set; } = ""; [Required, RegularExpression("Information|Warning|Error|Critical")] public string Level { get; set; } = "Information"; [Required, StringLength(4000)] public string Message { get; set; } = ""; [StringLength(200)]
        public string? RequestId
        {
            get; set;
        }
    }
}
