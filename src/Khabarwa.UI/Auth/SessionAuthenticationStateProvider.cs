using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Khabarwa.Application.Contracts.Auth;
using Khabarwa.UI.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.JSInterop;

namespace Khabarwa.UI.Auth;

public sealed class SessionAuthenticationStateProvider(HttpClient http, IJSRuntime js)
    : AuthenticationStateProvider
{
    private const string StorageKey = "khabarwa.auth.refresh.v1";
    private static readonly AuthenticationState Anonymous = new(new ClaimsPrincipal(new ClaimsIdentity()));
    private readonly SemaphoreSlim gate = new(1, 1);
    private AuthResponse? session;
    private bool initialized;

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        await EnsureSessionAsync();
        return CurrentState();
    }

    public async Task<string?> GetAccessTokenAsync(CancellationToken ct = default)
    {
        await EnsureSessionAsync(ct);
        return session is { } current && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow
            ? current.AccessToken : null;
    }

    public async Task<AuthUser?> LoginAsync(LoginRequest request, CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            using var response = await http.PostAsJsonAsync("api/v1/auth/login", request, ApiJsonContext.Default.LoginRequest, ct);
            if (response.StatusCode == HttpStatusCode.Unauthorized) return null;
            response.EnsureSuccessStatusCode();
            var result = await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AuthResponse, ct)
                ?? throw new InvalidOperationException("The login response is empty.");
            if (!IsValid(result)) throw new InvalidOperationException("The login response is invalid.");
            await SaveAsync(result);
            initialized = true;
            Publish();
            return result.User;
        }
        finally { gate.Release(); }
    }

    public async Task LogoutAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            var refresh = session?.RefreshToken ?? await ReadStoredAsync();
            await ClearAsync();
            initialized = true;
            Publish();
            if (!string.IsNullOrWhiteSpace(refresh))
            {
                using var response = await http.PostAsJsonAsync("api/v1/auth/logout",
                    new RefreshRequest(refresh), ApiJsonContext.Default.RefreshRequest, ct);
                response.EnsureSuccessStatusCode();
            }
        }
        finally { gate.Release(); }
    }

    private async Task EnsureSessionAsync(CancellationToken ct = default)
    {
        await gate.WaitAsync(ct);
        try
        {
            if (session is { } current && current.AccessTokenExpiresAt > DateTimeOffset.UtcNow.AddMinutes(1)) return;
            if (initialized && session is null) return;

            var refresh = session?.RefreshToken ?? await ReadStoredAsync();
            if (string.IsNullOrWhiteSpace(refresh))
            {
                session = null;
                initialized = true;
                return;
            }

            try
            {
                using var response = await http.PostAsJsonAsync("api/v1/auth/refresh",
                    new RefreshRequest(refresh), ApiJsonContext.Default.RefreshRequest, ct);
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest)
                {
                    await ClearAsync();
                    initialized = true;
                    Publish();
                    return;
                }

                response.EnsureSuccessStatusCode();
                var result = await response.Content.ReadFromJsonAsync(ApiJsonContext.Default.AuthResponse, ct);
                if (result is null || !IsValid(result))
                {
                    await ClearAsync();
                    initialized = true;
                    Publish();
                    return;
                }

                await SaveAsync(result);
                initialized = true;
                Publish();
            }
            catch (Exception ex) when (ex is HttpRequestException or System.Text.Json.JsonException
                || ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                // Keep the refresh credential after a transient error so later navigation can retry.
                if (session?.AccessTokenExpiresAt <= DateTimeOffset.UtcNow) session = null;
                initialized = session is not null;
                Publish();
            }
        }
        finally { gate.Release(); }
    }

    private static bool IsValid(AuthResponse value) =>
        !string.IsNullOrWhiteSpace(value.AccessToken) && !string.IsNullOrWhiteSpace(value.RefreshToken)
        && value.AccessTokenExpiresAt > DateTimeOffset.UtcNow
        && value.User is not null && value.User.Id != Guid.Empty
        && value.User.Role is "SuperAdmin" or "BackOfficeUser";

    private async Task SaveAsync(AuthResponse value)
    {
        session = value;
        try { await js.InvokeVoidAsync("sessionStorage.setItem", StorageKey, value.RefreshToken); }
        catch (JSException) { /* Continue in memory if browser storage is disabled. */ }
    }

    private async Task<string?> ReadStoredAsync()
    {
        try { return await js.InvokeAsync<string?>("sessionStorage.getItem", StorageKey); }
        catch (JSException) { return null; }
    }

    private async Task ClearAsync()
    {
        session = null;
        try { await js.InvokeVoidAsync("sessionStorage.removeItem", StorageKey); }
        catch (JSException) { /* In-memory session is still cleared. */ }
    }

    private AuthenticationState CurrentState()
    {
        if (session is not { } current || current.AccessTokenExpiresAt <= DateTimeOffset.UtcNow) return Anonymous;
        var user = current.User;
        return new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new Claim(ClaimTypes.Name, user.DisplayName),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role)
            ], "Khabarwa")));
    }

    public async Task UpdateDisplayNameAsync(AuthUser updated)
    {
        await gate.WaitAsync();
        try
        {
            if (session is { } current && current.User.Id == updated.Id)
            {
                session = current with { User = current.User with { DisplayName = updated.DisplayName } };
                Publish();
            }
        }
        finally { gate.Release(); }
    }

    private void Publish() => NotifyAuthenticationStateChanged(Task.FromResult(CurrentState()));
}
