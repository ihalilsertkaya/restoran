namespace Restoran.Api.Domain;

/// <summary>
/// İş kuralı ihlali. API'de 400 Bad Request olarak döner, mesajı kullanıcıya gösterilir.
/// </summary>
public class DomainException(string message) : Exception(message);
