using System.Security.Claims;
using CoreHr.Contracts.Companies;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CoreHr.Api.Companies;

internal static class CompanyConfigurationEndpoints
{
    public const string CompanyAdminPolicy = "CompanyAdmin";

    public static void MapCompanyConfiguration(this IEndpointRouteBuilder app)
    {
        // The company is the one of the authenticated account: the tenant filter and Row-Level Security leave
        // only that one, so nothing in the request can point at another company.
        var company = app.MapGroup("/company").RequireAuthorization(CompanyAdminPolicy);

        company.MapGet("/", GetAsync);
        company.MapPut("/", UpdateAsync);
    }

    private static async Task<IResult> GetAsync(CoreHrDbContext context, CancellationToken cancellationToken) =>
        Results.Ok(ToResponse(await context.Companies.SingleAsync(cancellationToken)));

    private static async Task<IResult> UpdateAsync(
        UpdateCompanyConfigurationRequest request,
        ClaimsPrincipal user,
        CoreHrDbContext context,
        CancellationToken cancellationToken)
    {
        // The row is locked until the edit and its entries are saved, so two edits at the same moment run one after
        // the other and each one's old values are what the previous one left.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var company = await context.Companies
            .FromSql($"SELECT * FROM companies FOR UPDATE")
            .SingleAsync(cancellationToken);

        IReadOnlyList<CompanyChange> changes;
        try
        {
            changes = company.Configure(request.Name, request.TimeZone, request.DefaultLanguage);
        }
        catch (ArgumentException exception)
        {
            return Results.Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: "The configuration is not valid.",
                detail: exception.Message);
        }

        // The edit and its entries are saved together, so a change never exists without its record.
        var accountId = Guid.Parse(user.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var occurredAt = DateTimeOffset.UtcNow;
        foreach (var change in changes)
        {
            context.AuditEntries.Add(AuditEntry.Create(
                company.Id, accountId, occurredAt, AuditEntry.CompanyConfigured, change.Field, change.OldValue, change.NewValue));
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Results.Ok(ToResponse(company));
    }

    private static CompanyConfigurationResponse ToResponse(Company company) =>
        new(company.Identifier, company.Name, company.TimeZone, company.DefaultLanguage);
}
