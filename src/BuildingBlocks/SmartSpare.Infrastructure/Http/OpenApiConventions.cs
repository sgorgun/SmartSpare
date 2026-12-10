using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace SmartSpare.Infrastructure.Http;

/// <summary>An example request body (<see cref="StatusCode"/> is <see langword="null"/>) or response body of an endpoint.</summary>
public sealed record OpenApiExampleMetadata(int? StatusCode, object Value);

/// <summary>Marks an endpoint whose 429 response carries <c>Retry-After</c> (the rate limiter adds it).</summary>
public sealed class RetryAfterMetadata
{
    public static RetryAfterMetadata Instance { get; } = new();
}

/// <summary>
/// What every SmartSpare API document adds to the generated descriptions (ADR 0019 §1): request and response examples
/// declared on the endpoint, the <c>code</c> and <c>traceId</c> members of every ProblemDetails, the
/// <c>Retry-After</c> header of 429 responses, how each operation authenticates (the session cookie, and the antiforgery
/// header on unsafe methods; docs/api/concepts/authentication.md) and a description of every tag.
/// </summary>
public static class OpenApiConventions
{
    /// <summary>The security scheme of the BFF session: the HttpOnly cookie the browser sends (ADR 0014, 0016).</summary>
    public const string SessionScheme = "session";

    /// <summary>The security scheme of the antiforgery request token every unsafe request sends (ADR 0014).</summary>
    public const string AntiforgeryScheme = "antiforgery";

    /// <summary>The session cookie's name (<c>BffDefaults.CookieName</c>, which this building block cannot reference).</summary>
    public const string SessionCookieName = "__Host-SmartSpare";

    /// <summary>
    /// What each tag of the documents groups. A tag without an entry keeps no description and fails the lint of the
    /// committed documents (docs/api/redocly.yaml, rule <c>tag-description</c>).
    /// </summary>
    private static readonly Dictionary<string, string> TagDescriptions = new(StringComparer.Ordinal)
    {
        ["Session"] = "Sign-in, sign-out, the current user, the antiforgery token and the deployed version: the BFF's own endpoints.",
        ["Identity"] = "User accounts, their rights and the own password.",
        ["Organisation"] = "Employees, positions and roles: the single source of rights (ADR 0026, 0028).",
        ["Inventory"] = "Stock, the stock ledger, adjustments, counter sales, transfers, imports and reference data.",
        ["Parts"] = "The parts catalogue, part analogues and the parts' responsible employees.",
        ["Adjustment reasons"] = "The catalogue of reasons a stock adjustment may give.",
        ["Brands"] = "The brand catalogue and its responsible employees.",
        ["Manufacturers"] = "The manufacturer catalogue and its account managers.",
        ["Warehouses"] = "The warehouse catalogue, the routes between warehouses and their responsible employees.",
        ["Exceptional demand"] = "Demand lines flagged as exceptional, which leave the forecasting series (US08).",
        ["Fleet"] = "Engine-hour readings, maintenance plans, due maintenance and service orders.",
        ["Machines"] = "The machine catalogue: customers' machines with their home hub.",
        ["Customers"] = "The customer catalogue; private customers' names are personal data and masked without the permission.",
        ["Machine models"] = "The machine model catalogue and the reference data a model picks from.",
        ["Service works"] = "The service work catalogue: operations with norm hours and standard kits.",
        ["Procurement"] = "Procurement's own endpoints.",
        ["Suppliers"] = "Suppliers, their contacts, the parts they offer with prices, and the default lead time.",
        ["Purchase orders"] = "Purchase orders with the four-eyes rule, approval thresholds and the supplier's export file.",
        ["Goods receipts"] = "Goods received against released purchase orders.",
        ["Forecasting"] = "Model versions, the planning policy, forecast runs, recommendations and their decisions, and \"try a series\".",
        ["Reporting"] = "The KPI dashboard and the audit ledger.",
    };

    /// <summary>A synthetic W3C trace id for examples.</summary>
    public const string ExampleTraceId = "0af7651916cd43dd8448eb211c80319c";

    /// <summary>The JSON options of the API: ASP.NET Core's web defaults (camelCase).</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Documents <paramref name="value"/> as the example request body.</summary>
    public static TBuilder WithRequestExample<TBuilder>(this TBuilder builder, object value)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new OpenApiExampleMetadata(null, value));

    /// <summary>Documents <paramref name="value"/> as the example body of the <paramref name="statusCode"/> response.</summary>
    public static TBuilder WithResponseExample<TBuilder>(this TBuilder builder, int statusCode, object value)
        where TBuilder : IEndpointConventionBuilder =>
        builder.WithMetadata(new OpenApiExampleMetadata(statusCode, value));

    /// <summary>Documents a 429 ProblemDetails with <c>Retry-After</c> and <see cref="SmartSpare.ApiContracts.ProblemCodes.TooManyRequests"/>.</summary>
    public static TBuilder ProducesTooManyRequests<TBuilder>(this TBuilder builder)
        where TBuilder : IEndpointConventionBuilder =>
        builder.ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithMetadata(RetryAfterMetadata.Instance)
            .WithResponseExample(StatusCodes.Status429TooManyRequests, Problem(
                StatusCodes.Status429TooManyRequests, "Too Many Requests", SmartSpare.ApiContracts.ProblemCodes.TooManyRequests));

    /// <summary>An example ProblemDetails body, member for member as the API writes it.</summary>
    public static IReadOnlyDictionary<string, object?> Problem(int status, string title, string code, string? detail = null)
    {
        var problem = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["type"] = TypeOf(status),
            ["title"] = title,
            ["status"] = status,
        };
        if (detail is not null)
        {
            problem["detail"] = detail;
        }

        problem[ProblemDetailsRegistration.CodeKey] = code;
        problem[ProblemDetailsRegistration.TraceIdKey] = ExampleTraceId;
        return problem;
    }

    /// <summary>The example problem body an expected error produces, as <c>ResultHttpExtensions.ToProblem</c> writes it.</summary>
    public static IReadOnlyDictionary<string, object?> Problem(SmartSpare.SharedKernel.Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var title = error.Type switch
        {
            SmartSpare.SharedKernel.ErrorType.Validation => "Validation failed",
            SmartSpare.SharedKernel.ErrorType.NotFound => "Resource not found",
            SmartSpare.SharedKernel.ErrorType.Conflict => "Conflict",
            SmartSpare.SharedKernel.ErrorType.Forbidden => "Operation not permitted",
            SmartSpare.SharedKernel.ErrorType.BusinessRule => "Business rule violated",
            _ => "Error",
        };
        return Problem(ResultHttpExtensions.StatusCodeFor(error.Type), title, error.Code, error.Description);
    }

    /// <summary>An example 400 validation problem with one failed field, as <c>ResultHttpExtensions.ToProblem</c> writes it.</summary>
    public static IReadOnlyDictionary<string, object?> ValidationProblem(string field, string message) =>
        new Dictionary<string, object?>(
            Problem(StatusCodes.Status400BadRequest, "Validation failed", "Validation", "One or more validation errors occurred."),
            StringComparer.Ordinal)
        {
            ["errors"] = new Dictionary<string, string[]>(StringComparer.Ordinal) { [field] = [message] },
        };

    /// <summary>Registers the transformers on one document.</summary>
    public static void Apply(OpenApiOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AddOperationTransformer(TransformOperation);
        options.AddOperationTransformer(DescribeSecurity);
        options.AddSchemaTransformer(TransformSchema);
        options.AddDocumentTransformer(DescribeNullableReferences);
        options.AddDocumentTransformer(DescribeTags);
    }

    /// <summary>
    /// How the operation authenticates: the session cookie unless the endpoint allows anonymous calls, and the antiforgery
    /// header on every unsafe method (sign-in included; <c>AntiforgeryValidationFilter</c>). An anonymous safe operation gets
    /// an empty requirement, which OpenAPI reads as "no authentication".
    /// </summary>
    private static Task DescribeSecurity(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var document = context.Document;
        if (document is null)
        {
            return Task.CompletedTask;
        }

        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var requirement = new OpenApiSecurityRequirement();
        if (!metadata.OfType<IAllowAnonymous>().Any())
        {
            requirement[Scheme(document, SessionScheme)] = [];
        }

        if (context.Description.HttpMethod is { } method && !HttpMethods.IsGet(method) && !HttpMethods.IsHead(method) && !HttpMethods.IsOptions(method))
        {
            requirement[Scheme(document, AntiforgeryScheme)] = [];
        }

        operation.Security = [requirement];
        return Task.CompletedTask;
    }

    /// <summary>A reference to one of the two schemes, declared in the document's components the first time an operation uses it.</summary>
    private static OpenApiSecuritySchemeReference Scheme(OpenApiDocument document, string name)
    {
        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>(StringComparer.Ordinal);
        if (!document.Components.SecuritySchemes.ContainsKey(name))
        {
            document.Components.SecuritySchemes[name] = name == SessionScheme
                ? new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Cookie,
                    Name = SessionCookieName,
                    Description = "The HttpOnly session cookie POST /bff/login sets; the browser sends it with every call. "
                        + "Clients never hold a token (ADR 0014, 0016).",
                }
                : new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.ApiKey,
                    In = ParameterLocation.Header,
                    Name = SmartSpare.ApiContracts.HttpHeaderNames.Antiforgery,
                    Description = "The antiforgery request token of GET /bff/antiforgery, required on every POST, PUT, PATCH and "
                        + "DELETE; fetch a new one after sign-in, because it is bound to the user.",
                };
        }

        return new OpenApiSecuritySchemeReference(name, document);
    }

    private static Task DescribeTags(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        foreach (var tag in document.Tags?.OfType<OpenApiTag>() ?? [])
        {
            if (string.IsNullOrEmpty(tag.Description) && tag.Name is { } name && TagDescriptions.TryGetValue(name, out var description))
            {
                tag.Description = description;
            }
        }

        return Task.CompletedTask;
    }

    /// <summary>
    /// A nullable property whose type is another schema is written as <c>oneOf: [null, $ref]</c> after the schema
    /// transformers ran, and loses its <c>[Description]</c>. Such a property gets the description of the schema it refers
    /// to, so every field stays described (ADR 0019 §1).
    /// </summary>
    private static Task DescribeNullableReferences(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        var components = document.Components?.Schemas;
        if (components is null)
        {
            return Task.CompletedTask;
        }

        foreach (var property in components.Values.OfType<OpenApiSchema>().SelectMany(s => s.Properties?.Values ?? []).OfType<OpenApiSchema>())
        {
            if (string.IsNullOrEmpty(property.Description)
                && property.OneOf?.OfType<OpenApiSchemaReference>().FirstOrDefault() is { } reference
                && reference.Reference.Id is { } id
                && components.TryGetValue(id, out var target)
                && !string.IsNullOrEmpty(target.Description))
            {
                property.Description = target.Description;
            }
        }

        return Task.CompletedTask;
    }

    private static Task TransformOperation(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        foreach (var example in metadata.OfType<OpenApiExampleMetadata>())
        {
            var content = example.StatusCode is { } status
                ? operation.Responses?.GetValueOrDefault(status.ToString(CultureInfo.InvariantCulture))?.Content
                : operation.RequestBody?.Content;
            foreach (var media in content?.Values ?? [])
            {
                if (media is OpenApiMediaType writable)
                {
                    writable.Example = JsonSerializer.SerializeToNode(example.Value, example.Value.GetType(), Json);
                }
            }
        }

        if (metadata.OfType<RetryAfterMetadata>().Any()
            && operation.Responses?.GetValueOrDefault("429") is OpenApiResponse tooMany)
        {
            tooMany.Headers ??= new Dictionary<string, IOpenApiHeader>(StringComparer.Ordinal);
            tooMany.Headers["Retry-After"] = new OpenApiHeader
            {
                Description = "Seconds to wait before the next attempt.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.Integer, Minimum = "1" },
            };
        }

        return Task.CompletedTask;
    }

    private static Task TransformSchema(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        // The web defaults read numbers from strings too, so the generator types them "integer | string" with a pattern.
        // The API always writes JSON numbers; that is the contract.
        if (schema.Type is { } type && (type.HasFlag(JsonSchemaType.Integer) || type.HasFlag(JsonSchemaType.Number)) && type.HasFlag(JsonSchemaType.String))
        {
            schema.Type = type & ~JsonSchemaType.String;
            schema.Pattern = null;
        }

        if (context.JsonTypeInfo.Type == typeof(ProblemDetails) || context.JsonTypeInfo.Type == typeof(HttpValidationProblemDetails))
        {
            schema.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
            schema.Properties[ProblemDetailsRegistration.CodeKey] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "Stable error code: SS-AUTH-001…005, SS-SYS-001, SS100–SS402 or <Module>.<Error> (docs/api/concepts/errors.md).",
            };
            schema.Properties[ProblemDetailsRegistration.TraceIdKey] = new OpenApiSchema
            {
                Type = JsonSchemaType.String,
                Description = "W3C trace id of the request, shown to users as \"Reference\".",
            };
            schema.Properties["reasons"] = new OpenApiSchema
            {
                Type = JsonSchemaType.Array,
                Items = new OpenApiSchema { Type = JsonSchemaType.String },
                Description = "Only with SS501: why the record cannot be archived, one reason per use.",
            };
        }

        return Task.CompletedTask;
    }

    /// <summary>The <c>type</c> ASP.NET Core writes for the status (<c>ProblemDetailsDefaults</c>).</summary>
    private static string TypeOf(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "https://tools.ietf.org/html/rfc9110#section-15.5.1",
        StatusCodes.Status401Unauthorized => "https://tools.ietf.org/html/rfc9110#section-15.5.2",
        StatusCodes.Status403Forbidden => "https://tools.ietf.org/html/rfc9110#section-15.5.4",
        StatusCodes.Status404NotFound => "https://tools.ietf.org/html/rfc9110#section-15.5.5",
        StatusCodes.Status429TooManyRequests => "https://tools.ietf.org/html/rfc6585#section-4",
        _ => "https://tools.ietf.org/html/rfc9110#section-15",
    };
}
