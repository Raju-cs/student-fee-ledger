namespace StudentFeeLedger.Domain.Exceptions;

/// <summary>
/// A business rule was violated (mapped to HTTP 422 by the API).
/// </summary>
public class DomainException : Exception
{
    public string Code { get; }

    public DomainException(string code, string message) : base(message)
    {
        Code = code;
    }
}
