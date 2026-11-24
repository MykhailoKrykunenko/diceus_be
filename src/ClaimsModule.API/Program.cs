using System.Text.Json.Serialization;
using ClaimsModule.API.Auth;
using ClaimsModule.API.Infrastructure;
using ClaimsModule.API.Services;
using ClaimsModule.Application;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Infrastructure;
using ClaimsModule.Persistence;
using Hangfire;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------- request context (user, tenant, correlation)
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpRequestContext>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpRequestContext>());
builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<HttpRequestContext>());
builder.Services.AddScoped<ICorrelationContext>(sp => sp.GetRequiredService<HttpRequestContext>());

// ---------------------------------------------------------------- layers
builder.Services
    .AddApplication(builder.Configuration)
    .AddPersistence(builder.Configuration)
    .AddInfrastructure(builder.Configuration);

// ---------------------------------------------------------------- mock JWT authentication
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.Section));
var jwt = builder.Configuration.GetSection(JwtOptions.Section).Get<JwtOptions>() ?? new JwtOptions();
if (jwt.SigningKey.Length < 32)
{
    throw new InvalidOperationException("Jwt:SigningKey must be configured with at least 32 characters.");
}

builder.Services.AddSingleton<MockTokenService>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = jwt.Key(),
            RoleClaimType = JwtClaims.Role,
            NameClaimType = JwtClaims.Name,
            ClockSkew = TimeSpan.FromMinutes(1)
        };
    });
builder.Services.AddAuthorization();

// ---------------------------------------------------------------- MVC, errors, OpenAPI
builder.Services
    .AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
    .ConfigureApiBehaviorOptions(o => o.InvalidModelStateResponseFactory = context =>
    {
        // Binding errors (bad enum value, malformed date) use the same 422 shape as business validation (spec 10.4).
        var problem = new Microsoft.AspNetCore.Mvc.ValidationProblemDetails(context.ModelState)
        {
            Type = "ValidationError",
            Title = "One or more validation errors occurred.",
            Status = StatusCodes.Status422UnprocessableEntity
        };
        return new Microsoft.AspNetCore.Mvc.UnprocessableEntityObjectResult(problem);
    });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();

var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p
    .WithOrigins(corsOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .WithExposedHeaders(HttpRequestContext.CorrelationHeader, "Idempotent-Replayed")));

// /health: used by App Service health checks and the deployment smoke test.
builder.Services.AddHealthChecks().AddDbContextCheck<ClaimsDbContext>("database");

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "Claims Module API", Version = "v1" });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Get a token from POST /api/auth/token, then paste it here."
    });
    options.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
    });
    // Readable schema names: PagedResult<AuditEntryDto> becomes "PagedResultOfAuditEntryDto".
    options.CustomSchemaIds(SchemaId);
    var xml = Path.Combine(AppContext.BaseDirectory, "ClaimsModule.API.xml");
    if (File.Exists(xml))
    {
        options.IncludeXmlComments(xml);
    }
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseMiddleware<CorrelationIdMiddleware>();

app.UseSwagger();
app.UseSwaggerUI(o => o.DocumentTitle = "Claims Module API");

app.UseHttpsRedirection();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<IdempotencyMiddleware>();

app.MapControllers();
app.MapHealthChecks("/health").AllowAnonymous();

ClaimsModule.Infrastructure.DependencyInjection.RegisterRecurringJobs(app.Services, app.Configuration);

if (app.Configuration.GetValue(ClaimsModule.Infrastructure.DependencyInjection.BackgroundJobsEnabledKey, true)
    && app.Environment.IsDevelopment())
{
    // Local-only dashboard (default authorization allows local requests only).
    app.MapHangfireDashboard("/hangfire");
}

app.Run();

static string SchemaId(Type type) =>
    type.IsGenericType
        ? $"{type.Name[..type.Name.IndexOf('`')]}Of{string.Join("And", type.GetGenericArguments().Select(SchemaId))}"
        : type.Name;

/// <summary>Entry point marker for WebApplicationFactory in integration tests.</summary>
public partial class Program;
