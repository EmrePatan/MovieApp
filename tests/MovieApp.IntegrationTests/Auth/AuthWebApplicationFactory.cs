using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MovieApp.Application.Abstractions.Identity;
using MovieApp.Infrastructure.Email;
using MovieApp.IntegrationTests.Support;

namespace MovieApp.IntegrationTests.Auth;

public sealed class AuthWebApplicationFactory : WebApplicationFactory<Program>
{
    public CapturingEmailSender EmailSender =>
        Services.GetRequiredService<CapturingEmailSender>();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        Environment.SetEnvironmentVariable(
            "PostgreSql__ConnectionString",
            AuthIntegrationDatabase.GetConnectionString());
        Environment.SetEnvironmentVariable(
            "Authentication__Jwt__SigningKey",
            IntegrationTestJwtSettings.SigningKey);

        builder.ConfigureAppConfiguration((_, configurationBuilder) =>
        {
            var configuration = IntegrationTestJwtSettings.CreateConfiguration();
            configuration["PostgreSql:ConnectionString"] = AuthIntegrationDatabase.GetConnectionString();
            configuration["Redis:ConnectionString"] = string.Empty;
            configuration["Redis:InstanceName"] = "MovieApp:";
            configuration["MovieProviders:Provider"] = "Fake";
            configuration["Cors:Enabled"] = "true";
            configuration["Cors:AllowedOrigins:0"] = "https://app.example.com";
            configuration["Authentication:PasswordReset:TokenLifetimeMinutes"] = "60";
            configuration["Authentication:PasswordReset:BaseUrl"] = "movieapp://reset-password";
            configuration["Authentication:EmailVerification:TokenLifetimeMinutes"] = "1440";
            configuration["Authentication:EmailVerification:BaseUrl"] = "movieapp://verify-email";
            configuration["Authentication:RateLimit:RegisterPermitLimit"] = "100";
            configuration["Authentication:RateLimit:LoginPermitLimit"] = "100";
            configuration["Authentication:RateLimit:ForgotPasswordPermitLimit"] = "100";
            configuration["Authentication:RateLimit:ResetPasswordPermitLimit"] = "100";
            configurationBuilder.AddInMemoryCollection(configuration);
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<ISocialIdentityTokenVerifier>();
            services.AddSingleton<ISocialIdentityTokenVerifier, IntegrationTestGoogleIdentityTokenVerifier>();
            services.AddSingleton<ISocialIdentityTokenVerifier, IntegrationTestAppleIdentityTokenVerifier>();
        });
    }
}
