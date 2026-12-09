using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using CoreHr.Api.IntegrationTests.Mail;
using CoreHr.Api.IntegrationTests.Persistence;
using CoreHr.Application.Mail;
using CoreHr.Contracts.Authentication;
using CoreHr.Contracts.Employees;
using CoreHr.Domain.Accounts;
using CoreHr.Domain.Auditing;
using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;
using CoreHr.Domain.Organization;
using CoreHr.Infrastructure.Accounts;
using CoreHr.Infrastructure.Tenancy;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoreHr.Api.IntegrationTests;

/// <summary>An employee puts, changes and removes their own photo, and the database keeps each company's photos apart.</summary>
public sealed class OwnPhotoEndpointTests(DatabaseFixture database) : IClassFixture<DatabaseFixture>, IAsyncLifetime
{
    private const string Password = "Correct-Horse-9";
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 15, 0, 0, TimeSpan.Zero);
    private static readonly byte[] PngHeader = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] JpegHeader = [0xFF, 0xD8, 0xFF, 0xE0];

    private readonly string _key = Guid.NewGuid().ToString("N");
    private int _number;

    private WebApplicationFactory<Program> _api = null!;

    public Task InitializeAsync()
    {
        _api = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder
            .UseEnvironment("Development")
            .UseSetting("ConnectionStrings:CoreHr", database.AppConnectionString)
            .UseSetting("Web:BaseUrl", "https://web.example")
            .ConfigureTestServices(services => services.AddSingleton<IMailSender>(new CapturingMailSender())));

        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _api.DisposeAsync();

    [Fact]
    public async Task The_employee_puts_a_png_and_it_is_kept_for_them_only()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var bea = await HireAsync(company, "Bea");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        var png = Image(PngHeader, 100 * 1024);

        var response = await client.PutAsync("/me/photo", Body(png, "image/png"));

        var kept = await PhotosAsync(company);
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var photo = Assert.Single(kept);
        Assert.Equal((ana.Id, company.Company.Id, "image/png"), (photo.EmployeeId, photo.TenantId, photo.ContentType));
        Assert.Equal(png, photo.Data);
        Assert.DoesNotContain(kept, other => other.EmployeeId == bea.Id);
    }

    [Fact]
    public async Task Several_first_uploads_at_once_all_succeed_and_leave_one_photo_and_one_audit_entry_each()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        var png = Image(PngHeader, 20 * 1024);

        var responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => client.PutAsync("/me/photo", Body(png, "image/png"))));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NoContent, response.StatusCode));
        Assert.Single(await PhotosAsync(company));
        Assert.Equal(8, (await EntriesAsync(company)).Count(entry => entry.Action == AuditEntry.EmployeePhotoChanged));
    }

    [Fact]
    public void The_web_and_the_api_agree_on_the_size_limit()
    {
        Assert.Equal(EmployeePhoto.MaxBytes, CoreHr.Contracts.Employees.PhotoLimits.MaxBytes);
    }

    [Fact]
    public async Task The_own_record_says_whether_there_is_a_photo()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var without = await client.GetFromJsonAsync<EmployeeResponse>("/me");
        await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        var with = await client.GetFromJsonAsync<EmployeeResponse>("/me");
        await client.DeleteAsync("/me/photo");
        var removed = await client.GetFromJsonAsync<EmployeeResponse>("/me");

        Assert.Equal((false, true, false), (without!.HasPhoto, with!.HasPhoto, removed!.HasPhoto));
    }

    [Fact]
    public async Task A_jpeg_is_kept_with_its_own_type_whatever_the_sender_declares()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsync("/me/photo", Body(Image(JpegHeader, 2000), "application/octet-stream"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("image/jpeg", Assert.Single(await PhotosAsync(company)).ContentType);
    }

    [Fact]
    public async Task A_new_photo_replaces_the_old_one_and_only_one_stays()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        var second = Image(JpegHeader, 3000);

        var response = await client.PutAsync("/me/photo", Body(second, "image/jpeg"));

        var photo = Assert.Single(await PhotosAsync(company));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("image/jpeg", photo.ContentType);
        Assert.Equal(second, photo.Data);
    }

    [Fact]
    public async Task Removing_the_photo_deletes_it_and_removing_none_is_still_fine()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));

        var removed = await client.DeleteAsync("/me/photo");
        var again = await client.DeleteAsync("/me/photo");

        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.NoContent), (removed.StatusCode, again.StatusCode));
        Assert.Empty(await PhotosAsync(company));
    }

    [Fact]
    public async Task A_text_file_named_like_a_picture_is_refused_and_nothing_is_kept()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        using var content = new MultipartFormDataContent { { new ByteArrayContent("just text"u8.ToArray()), "file", "photo.png" } };

        var multipart = await client.PutAsync("/me/photo", content);
        var text = await client.PutAsync("/me/photo", Body("just text"u8.ToArray(), "image/png"));
        var svg = await client.PutAsync("/me/photo", Body("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"u8.ToArray(), "image/svg+xml"));

        Assert.All(new[] { multipart, text, svg }, answer => Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode));
        Assert.Empty(await PhotosAsync(company));
    }

    [Fact]
    public async Task An_empty_body_is_refused()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        var response = await client.PutAsync("/me/photo", Body([], "image/png"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(await PhotosAsync(company));
    }

    [Fact]
    public async Task Five_hundred_kilobytes_are_kept_and_one_byte_more_is_refused_without_replacing_the_photo()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        var largest = Image(PngHeader, EmployeePhoto.MaxBytes);

        var fits = await client.PutAsync("/me/photo", Body(largest, "image/png"));
        var tooBig = await client.PutAsync("/me/photo", Body(Image(JpegHeader, EmployeePhoto.MaxBytes + 1), "image/jpeg"));

        var photo = Assert.Single(await PhotosAsync(company));
        Assert.Equal((HttpStatusCode.NoContent, HttpStatusCode.RequestEntityTooLarge), (fits.StatusCode, tooBig.StatusCode));
        Assert.Equal("image/png", photo.ContentType);
        Assert.Equal(largest, photo.Data);
    }

    [Fact]
    public async Task Putting_and_removing_the_photo_are_audited_without_the_picture()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        await client.PutAsync("/me/photo", Body(Image(JpegHeader, 1000), "image/jpeg"));
        await client.DeleteAsync("/me/photo");
        await client.DeleteAsync("/me/photo");

        var entries = (await EntriesAsync(company)).Where(entry => entry.Action.StartsWith("employee.photo", StringComparison.Ordinal)).ToList();
        Assert.Equal(
            new[] { AuditEntry.EmployeePhotoChanged, AuditEntry.EmployeePhotoChanged, AuditEntry.EmployeePhotoRemoved },
            entries.OrderBy(entry => entry.OccurredAt).Select(entry => entry.Action));
        Assert.All(entries, entry => Assert.Equal(ana.Id, entry.SubjectId));
        Assert.All(entries, entry => Assert.Equal((null, null, null), (entry.Field, entry.OldValue, entry.NewValue)));
    }

    [Fact]
    public async Task A_failed_upload_leaves_no_trace_in_the_audit()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);

        await client.PutAsync("/me/photo", Body("just text"u8.ToArray(), "image/png"));

        Assert.DoesNotContain(await EntriesAsync(company), entry => entry.Action.StartsWith("employee.photo", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_account_tied_to_nobody_has_no_photo_to_put_or_remove()
    {
        var company = await CompanyAsync();
        var client = await SignedInAsync(AccountRole.Employee, company, null);

        var put = await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        var delete = await client.DeleteAsync("/me/photo");

        Assert.Equal((HttpStatusCode.NotFound, HttpStatusCode.NotFound), (put.StatusCode, delete.StatusCode));
        Assert.Empty(await PhotosAsync(company));
    }

    [Theory]
    [InlineData(AccountRole.Hr)]
    [InlineData(AccountRole.Manager)]
    [InlineData(AccountRole.CompanyAdmin)]
    [InlineData(AccountRole.PlatformAdmin)]
    public async Task Only_an_employee_changes_a_photo(AccountRole role)
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(role, role == AccountRole.PlatformAdmin ? null : company.Company, role == AccountRole.PlatformAdmin ? null : ana.Id);

        var put = await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        var delete = await client.DeleteAsync("/me/photo");

        Assert.Equal((HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (put.StatusCode, delete.StatusCode));
        Assert.Empty(await PhotosAsync(company));
    }

    [Fact]
    public async Task Without_a_session_there_is_no_photo_to_change()
    {
        var client = _api.CreateClient();

        var put = await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        var delete = await client.DeleteAsync("/me/photo");

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (put.StatusCode, delete.StatusCode));
    }

    [Fact]
    public async Task The_database_shows_each_company_only_its_own_photos()
    {
        var first = await CompanyAsync();
        var second = await CompanyAsync();
        var ana = await HireAsync(first, "Ana");
        var cora = await HireAsync(second, "Cora");
        await (await SignedInAsync(AccountRole.Employee, first, ana.Id)).PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));
        await (await SignedInAsync(AccountRole.Employee, second, cora.Id)).PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));

        var seenByFirst = await PhotosAsync(first);
        var seenByNobody = await PhotosAsync(null);

        Assert.Equal(ana.Id, Assert.Single(seenByFirst).EmployeeId);
        Assert.Empty(seenByNobody);
    }

    [Fact]
    public async Task The_database_keeps_one_photo_per_employee()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        var client = await SignedInAsync(AccountRole.Employee, company, ana.Id);
        await client.PutAsync("/me/photo", Body(Image(PngHeader, 1000), "image/png"));

        await using var context = database.CreateAppContext(company.Company.Id);
        context.EmployeePhotos.Add(EmployeePhoto.Create(company.Company.Id, ana.Id, "image/png", [.. PngHeader, 1], Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task A_photo_cannot_be_put_for_an_employee_of_another_company()
    {
        var first = await CompanyAsync();
        var second = await CompanyAsync();
        var cora = await HireAsync(second, "Cora");

        await using var context = database.CreateAppContext(first.Company.Id);
        context.EmployeePhotos.Add(EmployeePhoto.Create(first.Company.Id, cora.Id, "image/png", [.. PngHeader, 1], Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    [Fact]
    public async Task The_application_role_has_only_the_data_access_the_photos_need()
    {
        await using var connection = new Npgsql.NpgsqlConnection(database.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            "SELECT string_agg(privilege_type, ',' ORDER BY privilege_type) FROM information_schema.role_table_grants "
            + "WHERE table_name = 'employee_photos' AND grantee = 'corehr_app'",
            connection);

        Assert.Equal("DELETE,INSERT,SELECT,UPDATE", await command.ExecuteScalarAsync() as string);
    }

    [Fact]
    public async Task The_database_refuses_what_is_not_a_photo_even_if_the_application_let_it_through()
    {
        var company = await CompanyAsync();
        var ana = await HireAsync(company, "Ana");
        await using var context = database.CreateAppContext(company.Company.Id);
        context.EmployeePhotos.Add(EmployeePhoto.Create(company.Company.Id, ana.Id, "image/gif", [.. PngHeader, 1], Now));

        await Assert.ThrowsAsync<DbUpdateException>(() => context.SaveChangesAsync());
    }

    private static byte[] Image(byte[] header, int length)
    {
        var bytes = new byte[length];
        header.CopyTo(bytes, 0);

        return bytes;
    }

    private static ByteArrayContent Body(byte[] bytes, string contentType)
    {
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);

        return content;
    }

    private async Task<List<EmployeePhoto>> PhotosAsync(Tenant? company)
    {
        await using var context = database.CreateAppContext(company?.Company.Id);

        return await context.EmployeePhotos.AsNoTracking().ToListAsync();
    }

    private async Task<List<AuditEntry>> EntriesAsync(Tenant company)
    {
        await using var context = database.CreateAppContext(company.Company.Id);

        return await context.AuditEntries.ToListAsync();
    }

    private async Task<EmployeeResponse> HireAsync(Tenant company, string name, string? phone = null, string? personal = null, string? address = null)
    {
        var response = await company.Hr.PostAsJsonAsync("/employees", NewEmployee(company, name) with { Phone = phone, PersonalEmail = personal, Address = address });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content.ReadFromJsonAsync<EmployeeResponse>())!;
    }

    private EmployeeRequest NewEmployee(Tenant company, string name)
    {
        var number = Interlocked.Increment(ref _number);

        return new(
            name, "Perez", company.DocumentTypeId, $"D{number}-{_key[..10]}", $"{name.ToLowerInvariant()}{number}-{_key}@andina.example",
            new DateOnly(2026, 3, 1), company.PositionId, company.DepartmentId, Version: 1);
    }

    private async Task<Tenant> CompanyAsync()
    {
        var company = Company.Create($"me-{Guid.NewGuid():N}", $"Company {Guid.NewGuid():N}", "UTC", "en", Now);
        var department = Department.Create(company.Id, "Sales", Now);
        var position = Position.Create(company.Id, "Analyst", Now);
        var type = IdentityDocumentType.Create(company.Id, "Passport", Now);
        await using (var context = database.CreateAppContext(company.Id))
        {
            context.AddRange(company, department, position, type);
            await context.SaveChangesAsync();
        }

        return new Tenant(company, await SignedInAsync(AccountRole.Hr, company, null), type.Id, position.Id, department.Id);
    }

    private async Task<HttpClient> SignedInAsync(AccountRole role, Tenant company, Guid? employeeId) =>
        await SignedInAsync(role, company.Company, employeeId);

    // The account is tied to its employee as an invitation would have done.
    private async Task<HttpClient> SignedInAsync(AccountRole role, Company? company, Guid? employeeId)
    {
        var email = $"user-{Guid.NewGuid():N}@example.com";

        using (var scope = _api.Services.CreateScope())
        {
            scope.ServiceProvider.GetRequiredService<MutableTenantContext>().TenantId = company?.Id;
            var account = Account.Create(email, role, company?.Id);
            if (employeeId is { } id)
            {
                account.LinkTo(id);
            }

            var created = await scope.ServiceProvider.GetRequiredService<UserManager<Account>>().CreateAsync(account, Password);
            Assert.True(created.Succeeded);
        }

        var client = _api.CreateClient();
        var login = await client.PostAsJsonAsync("/auth/login", new LoginRequest(email, Password));
        var token = (await login.Content.ReadFromJsonAsync<TokenResponse>())!.AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

        return client;
    }

    private sealed record Tenant(Company Company, HttpClient Hr, Guid DocumentTypeId, Guid PositionId, Guid DepartmentId);

    private sealed record TokenResponse(string AccessToken);
}
