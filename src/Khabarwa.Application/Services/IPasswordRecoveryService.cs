namespace Khabarwa.Application.Services;

public interface IPasswordRecoveryService
{
    Task RequestAsync(string email, CancellationToken ct);
    Task<bool> CompleteAsync(string token, string password, CancellationToken ct);
}

public interface IRecoveryEmailSender
{
    bool IsConfigured { get; }
    Task SendAsync(string email, string token, CancellationToken ct);
}
