namespace Khabarwa.UI.Services;

public sealed record ToastMessage(Guid Id, string Text, bool IsError);
public sealed class ToastService
{
    public event Action<ToastMessage>? Raised;
    public void Success(string message) => Raised?.Invoke(new(Guid.NewGuid(), message, false));
    public void Error(string message) => Raised?.Invoke(new(Guid.NewGuid(), message, true));
}
