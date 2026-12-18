using System.Security.Claims;

namespace SampleMvcApp.Security;

public static class OwnerAuthorization
{
    public static bool IsOwner(ClaimsPrincipal principal, string? configuredOwnerSubject)
    {
        if (string.IsNullOrWhiteSpace(configuredOwnerSubject)) return false;
        var subject = principal.FindFirst("sub")?.Value
            ?? principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        return !string.IsNullOrWhiteSpace(subject)
            && string.Equals(subject, configuredOwnerSubject, StringComparison.Ordinal);
    }
}
