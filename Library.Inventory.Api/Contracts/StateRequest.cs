
namespace Library.Inventory.Api.Contracts
{
    public class StateRequest
    {
        public Guid OperationId
        {
            get; set;
        }
        public string Action { get; set; } = "";
        public Guid? ReservationId { get; set; }
    }
}


