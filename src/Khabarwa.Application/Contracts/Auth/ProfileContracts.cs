using System.ComponentModel.DataAnnotations;

namespace Khabarwa.Application.Contracts.Auth;

public sealed record UpdateProfileRequest([Required, StringLength(120)] string DisplayName);
