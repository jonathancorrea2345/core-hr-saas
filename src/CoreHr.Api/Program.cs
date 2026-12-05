using CoreHr.Api.Health;
using CoreHr.Application.Tenancy;
using CoreHr.Infrastructure.Persistence;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

// Until authentication exists, no request acts for a company.
builder.Services.AddScoped<ITenantContext, NoTenantContext>();
var connectionString = builder.Configuration.GetConnectionString("CoreHr");
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException("ConnectionStrings:CoreHr is not configured.");
}

builder.Services.AddDbContext<CoreHrDbContext>(options => options.UseNpgsql(connectionString));

builder.Services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();

app.MapHealthChecks("/health");

app.Run();
