using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using OrderManagement.Api.Common.Authentication;
using OrderManagement.Api.Common.Errors;
using OrderManagement.Api.Common.OpenApi;
using OrderManagement.Api.Common.Paging;
using OrderManagement.Domain.Common.Results;

namespace OrderManagement.Api;

/// <summary>
///     Registers the API layer: controllers, error responses, JWT
///     authentication and the OpenAPI document.
/// </summary>
/// <remarks>
///     Where it is called: in <c>Program.cs</c>, as part of
///     <c>AddPresentation().AddApplication().AddInfrastructure(...)</c>.
/// </remarks>
public static class DependencyInjection
{
    public static IServiceCollection AddPresentation(
        this IServiceCollection services)
    {
        AddControllers(services);
        AddErrorResponses(services);
        AddAuthentication(services);
        AddPaging(services);

        // A lambda, and not a method group: the source generator that
        // brings the XML comments into the document intercepts only the
        // AddOpenApi calls it recognizes, and a method group is not one.
        services.AddOpenApi(options => ConfigureOpenApi(options));

        return services;
    }

    private static void ConfigureOpenApi(
        Microsoft.AspNetCore.OpenApi.OpenApiOptions options)
    {
        options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
        options.AddOperationTransformer<BearerSecurityRequirementTransformer>();
    }

    private static void AddControllers(IServiceCollection services)
    {
        services.AddControllers(ConfigureMvc)
            .ConfigureApiBehaviorOptions(ConfigureApiBehavior)
            .AddJsonOptions(ConfigureJson);

        // The same rule for the OpenAPI document, which reads these other
        // options (the minimal APIs'), and not the controllers'.
        services.ConfigureHttpJsonOptions(ConfigureDocumentJson);

        // Unreadable input (malformed JSON) is a 400 with Request.Invalid.
        static void ConfigureMvc(MvcOptions options)
        {
            // Why: a non-nullable parameter is "required" by default, so
            // unreadable JSON also got a second, confusing error ("The
            // request field is required."). Missing fields still reach the
            // validators, which answer with the domain's error codes.
            options.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes =
                true;
        }

        static void ConfigureApiBehavior(ApiBehaviorOptions options)
        {
            options.InvalidModelStateResponseFactory =
                InvalidRequestResponse.Create;
        }

        static void ConfigureJson(JsonOptions options)
        {
            // Why: the JSON reader's messages may echo internal type
            // names; the client gets a generic message instead.
            options.AllowInputFormatterExceptionMessages = false;

            // Why: the web defaults also accept numbers written as text
            // ("quantity": "2"), and the API document then shows every
            // number as "number or string". Strict: a number is a number.
            options.JsonSerializerOptions.NumberHandling =
                JsonNumberHandling.Strict;
        }

        static void ConfigureDocumentJson(
            Microsoft.AspNetCore.Http.Json.JsonOptions options)
        {
            options.SerializerOptions.NumberHandling =
                JsonNumberHandling.Strict;
        }
    }

    private static void AddErrorResponses(IServiceCollection services)
    {
        services
            .AddSingleton<ProblemDetailsFactory, ApiProblemDetailsFactory>();
        services.AddProblemDetails(ConfigureProblemDetails);
        services.AddExceptionHandler<GlobalExceptionHandler>();

        // The problems ASP.NET Core writes outside the controllers (a 401
        // from the JWT handler, a 404 for an unknown route) get their
        // errorCodes here.
        static void ConfigureProblemDetails(ProblemDetailsOptions options)
        {
            options.CustomizeProblemDetails = AddRequestErrorCode;
        }
    }

    private static void AddRequestErrorCode(ProblemDetailsContext context)
    {
        ProblemDetails problem = context.ProblemDetails;
        bool hasCodes = problem.Extensions
            .ContainsKey(ApiProblemDetailsFactory.ErrorCodesKey);
        if (hasCodes)
        {
            return;
        }

        int statusCode =
            problem.Status ?? context.HttpContext.Response.StatusCode;
        Error? error = RequestErrors.ForStatusCode(statusCode);
        if (error is null)
        {
            return;
        }

        string[] errorCodes = [error.Code];
        problem.Extensions[ApiProblemDetailsFactory.ErrorCodesKey] =
            errorCodes;
    }

    private static void AddPaging(IServiceCollection services)
    {
        services.AddOptions<PagingOptions>()
            .BindConfiguration(PagingOptions.SectionName)
            .Validate(
                options => Enum.IsDefined(options.Mode),
                "Paging:Mode must be Offset or Cursor.")
            .ValidateOnStart();
    }

    private static void AddAuthentication(IServiceCollection services)
    {
        services.AddOptions<JwtOptions>()
            .BindConfiguration(JwtOptions.SectionName)
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Issuer),
                "Jwt:Issuer is required.")
            .Validate(
                options => !string.IsNullOrWhiteSpace(options.Audience),
                "Jwt:Audience is required.")
            .Validate(
                options => options.HasValidSigningKey(),
                $"Jwt:SigningKey must have at least "
                + $"{JwtOptions.MinimumSigningKeyBytes} bytes. Set it "
                + "outside the repository (Jwt__SigningKey).")
            .ValidateOnStart();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(
                JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>>(ConfigureJwtBearer);

        // Why a fallback policy: an endpoint someone forgets to mark is
        // closed, not open. Only [AllowAnonymous] opens one.
        AuthorizationPolicy requireAuthenticatedUser =
            new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(requireAuthenticatedUser);

        services.AddSingleton<DevelopmentTokenIssuer>();
    }

    private static void ConfigureJwtBearer(
        JwtBearerOptions bearer,
        IOptions<JwtOptions> jwtOptions)
    {
        JwtOptions jwt = jwtOptions.Value;
        SymmetricSecurityKey signingKey = jwt.CreateSigningKey();

        // Keeps the claim names of the token ("sub"), instead of mapping
        // them to the long .NET names.
        bearer.MapInboundClaims = false;
        bearer.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = signingKey,
            // Only the algorithm this API signs with: a token signed in
            // another way (or "none") is refused.
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = CustomerClaims.CustomerId
        };
    }
}
