using Microsoft.OpenApi.Models;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace AmanAI.Api.Common.OpenApi;

/// <summary>
/// Adds the right security requirement to each operation: the DeviceKey header on device
/// endpoints and the Bearer JWT everywhere else. A single global Bearer requirement made
/// the documented contract wrong for /ingest, which never accepts a JWT.
/// </summary>
public class SecurityRequirementsOperationFilter : IOperationFilter
{
    private const string BearerScheme = "Bearer";
    private const string DeviceKeyScheme = "DeviceKey";

    public void Apply(OpenApiOperation operation, OperationFilterContext context)
    {
        var usesDeviceKey = UsesDeviceKey(context.MethodInfo);

        var scheme = usesDeviceKey ? DeviceKeyScheme : BearerScheme;

        operation.Security.Clear();
        operation.Security.Add(new OpenApiSecurityRequirement
        {
            {
                new OpenApiSecurityScheme
                {
                    Reference = new OpenApiReference
                    {
                        Type = ReferenceType.SecurityScheme,
                        Id = scheme
                    }
                },
                Array.Empty<string>()
            }
        });

        operation.Responses.TryAdd("400", Describe("The request body or query is invalid.", "validation_failed"));
        operation.Responses.TryAdd("401", Describe("Authentication is missing or invalid.", "unauthorized"));
        operation.Responses.TryAdd("403", Describe("Authenticated, but not allowed to do this.", "forbidden"));
        operation.Responses.TryAdd("404", Describe("The resource does not exist, or is not visible to the caller.", "not_found"));
        operation.Responses.TryAdd("409", Describe("The request conflicts with the current state.", "conflict"));
        operation.Responses.TryAdd("429", Describe("Rate limit exceeded. Retry after the interval in the Retry-After header.", "too_many_requests"));
    }

    private static bool UsesDeviceKey(System.Reflection.MethodInfo method)
    {
        var authorize = method
            .GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), inherit: true)
            .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>()
            .Concat(
                (method.DeclaringType?.GetCustomAttributes(
                        typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), inherit: true)
                    ?? Array.Empty<object>())
                .Cast<Microsoft.AspNetCore.Authorization.AuthorizeAttribute>());

        return authorize.Any(attribute =>
            attribute.AuthenticationSchemes?.Contains(DeviceKeyScheme, StringComparison.OrdinalIgnoreCase) == true);
    }

    private static OpenApiResponse Describe(string description, string code) =>
        new()
        {
            Description = $"{description} `code: {code}`"
        };
}
