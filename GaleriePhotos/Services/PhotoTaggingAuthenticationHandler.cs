using System;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GaleriePhotos.Services;

public sealed class PhotoTaggingAuthenticationHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> authenticationOptions,
    ILoggerFactory logger, UrlEncoder encoder, IOptions<PhotoTaggingOptions> taggingOptions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(authenticationOptions, logger, encoder)
{
    public const string SchemeName = "PhotoTaggingAgent";

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var token = taggingOptions.Value.AgentToken;
        if (string.IsNullOrEmpty(token) ||
            !AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var authorization) ||
            !string.Equals(authorization.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            authorization.Parameter is not { } suppliedToken ||
            !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(suppliedToken), Encoding.UTF8.GetBytes(token)))
            return Task.FromResult(AuthenticateResult.Fail("Invalid tagging agent credentials."));

        var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "photo-tagging-agent")], SchemeName);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), SchemeName)));
    }
}
