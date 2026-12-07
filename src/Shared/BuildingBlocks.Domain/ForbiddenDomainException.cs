namespace BuildingBlocks.Domain;

/// <summary>
/// Exceção de domínio específica para violações de controle de acesso / BOLA / IDOR,
/// permitindo que a camada HTTP mapeie o erro para 403 Forbidden em vez de 400 Bad Request.
/// </summary>
public class ForbiddenDomainException : DomainException
{
    public ForbiddenDomainException(string message) : base(message)
    {
    }
}
