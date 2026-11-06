namespace Library.Fines.Api.Infrastructure
{
    public class ConflictException(string message) : Exception(message)
    {
    }
}
