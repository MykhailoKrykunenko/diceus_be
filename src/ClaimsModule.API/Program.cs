using ClaimsModule.API.Services;
using ClaimsModule.Application;
using ClaimsModule.Application.Common.Abstractions;
using ClaimsModule.Infrastructure;
using ClaimsModule.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpRequestContext>();
builder.Services.AddScoped<ICurrentUser>(sp => sp.GetRequiredService<HttpRequestContext>());
builder.Services.AddScoped<ICurrentTenant>(sp => sp.GetRequiredService<HttpRequestContext>());
builder.Services.AddScoped<ICorrelationContext>(sp => sp.GetRequiredService<HttpRequestContext>());

builder.Services
    .AddApplication(builder.Configuration)
    .AddPersistence(builder.Configuration)
    .AddInfrastructure(builder.Configuration);

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

app.UseSwagger();
app.UseSwaggerUI();

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();
