using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

namespace CoreHr.Web.Tests;

/// <summary>What the simulated API knows and what happened to it. Tests change it to set up each case.</summary>
internal sealed class FakeApiState
{
    public const string Password = "correct";
    public const string StrongPassword = "New-Horse-1!";

    /// <summary>Accounts that sign in with <see cref="Password"/>: email, role, company, must change the password.</summary>
    public Dictionary<string, FakeAccount> Accounts { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["platform@corehr.example"] = new("PlatformAdmin", null, false),
        ["admin@andina.example"] = new("CompanyAdmin", "Andina Foods", false),
        ["new-admin@andina.example"] = new("CompanyAdmin", "Andina Foods", true),
        ["employee@andina.example"] = new("Employee", "Andina Foods", false),
        ["hr@andina.example"] = new("Hr", "Andina Foods", false),
        ["manager@andina.example"] = new("Manager", "Andina Foods", false),
    };

    /// <summary>Accounts whose session the API rejects with 401, as when the company is suspended.</summary>
    public HashSet<string> RejectedSessions { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The companies the platform admin sees, in the order the API lists them.</summary>
    public List<FakeCompany> Companies { get; } =
    [
        new("andina-foods", "Andina Foods", "Active"),
        new("harbor-analytics", "Harbor Analytics", "Suspended"),
    ];

    /// <summary>The configuration of the company that every company account of the simulation belongs to.</summary>
    public FakeConfiguration Configuration { get; } = new("andina-foods", "Andina Foods", "UTC", "es");

    public sealed class FakeConfiguration(string identifier, string name, string timeZone, string defaultLanguage)
    {
        public string Identifier { get; } = identifier;

        public string Name { get; set; } = name;

        public string TimeZone { get; set; } = timeZone;

        public string DefaultLanguage { get; set; } = defaultLanguage;
    }

    /// <summary>The code of the one recovery link the simulated API accepts.</summary>
    public const string ValidResetCode = "valid-code";

    /// <summary>The emails the web asked the API to send a recovery link to, in order.</summary>
    public List<string> RecoveryRequests { get; } = [];

    /// <summary>The reset calls the API accepted: email and new password.</summary>
    public List<(string Email, string NewPassword)> Resets { get; } = [];

    /// <summary>The accounts of the company that the Company Admin sees in the list of users.</summary>
    public List<FakeUser> Users { get; } =
    [
        new("admin@andina.example", "CompanyAdmin", "Active"),
        new("maria@andina.example", "Hr", "Active"),
        new("pending@andina.example", "Employee", "Pending"),
    ];

    /// <summary>The resends the API received, by account id.</summary>
    public List<Guid> Resends { get; } = [];

    /// <summary>The role changes the API received: the account and the new role.</summary>
    public List<(Guid Id, string Role)> RoleChanges { get; } = [];

    /// <summary>The deactivations the API received, by account id.</summary>
    public List<Guid> Deactivations { get; } = [];

    /// <summary>When set, the API answers 502 to an invitation or a resend: the mail did not leave.</summary>
    public bool MailFails { get; set; }

    public sealed class FakeUser(string email, string role, string status)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string Email { get; } = email;

        public string Role { get; set; } = role;

        public string Status { get; set; } = status;
    }

    /// <summary>The departments of the company that HR sees: a root with a child, and another root.</summary>
    public List<FakeDepartment> Departments { get; } =
    [
        new("Finance", null),
        new("Sales", null),
    ];

    public sealed class FakeDepartment(string name, Guid? parentId)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string Name { get; set; } = name;

        public Guid? ParentId { get; set; } = parentId;
    }

    /// <summary>The positions of the company that HR sees.</summary>
    public List<FakePosition> Positions { get; } =
    [
        new("Accountant"),
        new("Seller"),
    ];

    public sealed class FakePosition(string name)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string Name { get; set; } = name;
    }

    private List<FakeEmployee>? _employees;

    /// <summary>The fields the API rejects in the next employee it receives.</summary>
    public string[] RejectedFields { get; set; } = [];

    /// <summary>The day the API says it is for the company.</summary>
    public DateOnly Today { get; } = new(2026, 12, 7);

    /// <summary>The effective date received with the last employee saved.</summary>
    public DateOnly? LastEffectiveFrom { get; set; }

    /// <summary>The last termination sent to the API.</summary>
    public CoreHr.Contracts.Employees.TerminationRequest? LastTermination { get; set; }

    /// <summary>The last anonymization sent to the API.</summary>
    public CoreHr.Contracts.Employees.AnonymizationRequest? LastAnonymization { get; set; }

    /// <summary>The title of the conflict the API answers to an anonymization; none accepts it.</summary>
    public string? AnonymizationConflict { get; set; }

    /// <summary>The last rehire sent to the API.</summary>
    public CoreHr.Contracts.Employees.RehireRequest? LastRehire { get; set; }

    /// <summary>The people of the team of the manager that the API lists.</summary>
    public List<CoreHr.Contracts.Employees.TeamMemberResponse> Team { get; } = [];

    /// <summary>The record of the signed-in employee that the API gives; none means an account tied to nobody.</summary>
    public CoreHr.Contracts.Employees.EmployeeResponse? Own { get; set; }

    /// <summary>The last contact data sent to the API.</summary>
    public CoreHr.Contracts.Employees.ContactRequest? LastContact { get; set; }

    /// <summary>The people of the org chart that the API lists.</summary>
    public List<CoreHr.Contracts.Employees.OrgChartNodeResponse> OrgChart { get; } = [];

    /// <summary>The status the API answers to putting the own photo; the default accepts it.</summary>
    public HttpStatusCode OwnPhotoAnswer { get; set; } = HttpStatusCode.NoContent;

    /// <summary>The title of the problem that goes with <see cref="OwnPhotoAnswer"/> when it is a refusal.</summary>
    public string? OwnPhotoProblem { get; set; }

    /// <summary>What the API was last sent as the own photo.</summary>
    public byte[]? LastPhoto { get; set; }

    /// <summary>How many times the API was asked to remove the own photo.</summary>
    public int PhotoRemovals { get; set; }

    /// <summary>The photos the API holds, by employee, with the validator it gives them.</summary>
    public Dictionary<Guid, (string ContentType, byte[] Data, string ETag)> Photos { get; } = [];

    /// <summary>The news the API holds, the newest first.</summary>
    public List<CoreHr.Contracts.News.NewsResponse> News { get; } = [];

    /// <summary>The images of the news, by news, with the validator the API gives them.</summary>
    public Dictionary<Guid, (string ContentType, byte[] Data, string ETag)> NewsImages { get; } = [];

    /// <summary>What the API received to create (no id) or edit a piece of news, in order.</summary>
    public List<(Guid? Id, CoreHr.Contracts.News.NewsRequest Request)> NewsWrites { get; } = [];

    /// <summary>The refusal the API gives to the next creation or edit, once: its status, title and the fields it names.</summary>
    public (HttpStatusCode Status, string Title, string[] Fields)? NextNewsRefusal { get; set; }

    /// <summary>The refusal the API gives to the next image upload, once.</summary>
    public (HttpStatusCode Status, string Title)? NextNewsImageRefusal { get; set; }

    /// <summary>The bytes the API received as the image of a piece of news, in order.</summary>
    public List<(Guid Id, byte[] Data)> NewsImageUploads { get; } = [];

    public List<Guid> NewsImageRemovals { get; } = [];

    public List<Guid> NewsDeletions { get; } = [];

    /// <summary>The validator the web last sent when asking for a photo.</summary>
    public string? LastIfNoneMatch { get; set; }

    /// <summary>The status the API answers to an import; the default accepts it.</summary>
    public HttpStatusCode ImportAnswer { get; set; } = HttpStatusCode.OK;

    /// <summary>The body that goes with <see cref="ImportAnswer"/>.</summary>
    public object ImportBody { get; set; } = new CoreHr.Contracts.Employees.EmployeeImportResponse(3);

    /// <summary>What the API was last sent as the file to import.</summary>
    public byte[]? LastImport { get; set; }

    /// <summary>The file of personal data the API gives, whoever it is about.</summary>
    public byte[] PersonalData { get; } = "{\"firstName\":\"Ana\"}"u8.ToArray();

    /// <summary>The import template the API gives.</summary>
    public byte[] ImportTemplate { get; } = "first_name,last_name\r\n"u8.ToArray();

    /// <summary>The title of the conflict the API answers to a contact change; none accepts it.</summary>
    public string? OwnConflict { get; set; }

    /// <summary>The query of the last search of employees.</summary>
    public string? LastEmployeeQuery { get; set; }

    /// <summary>The employees of the company that HR sees, built over its first positions and departments.</summary>
    public List<FakeEmployee> Employees => _employees ??=
    [
        new("Ana", "Gómez", "ana@andina.example", Positions[0].Id, Departments[0].Id)
        {
            DocumentTypeId = DocumentTypes[0].Id,
            DocumentNumber = "DOC-1",
        },
        new("Luis", "Pérez", "luis@andina.example", Positions[1].Id, Departments[1].Id)
        {
            DocumentTypeId = DocumentTypes[0].Id,
            DocumentNumber = "DOC-2",
        },
    ];

    public sealed class FakeEmployee(string firstName, string lastName, string workEmail, Guid positionId, Guid departmentId)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string FirstName { get; set; } = firstName;

        public string LastName { get; set; } = lastName;

        public string WorkEmail { get; set; } = workEmail;

        public Guid PositionId { get; set; } = positionId;

        public Guid DepartmentId { get; set; } = departmentId;

        public Guid DocumentTypeId { get; set; }

        public string DocumentNumber { get; set; } = string.Empty;

        public DateOnly HireDate { get; set; } = new(2026, 1, 10);

        public string? Phone { get; set; }

        public string? PersonalEmail { get; set; }

        public string? Address { get; set; }

        public int Version { get; set; } = 1;

        public Guid? ManagerId { get; set; }

        public DateOnly? TerminatedOn { get; set; }

        public bool IsAnonymized { get; set; }

        public List<CoreHr.Contracts.Employees.EmployeeHistoryEntry> History { get; } = [];
    }

    /// <summary>The identity document types of the company that its Company Admin sees.</summary>
    public List<FakeDocumentType> DocumentTypes { get; } =
    [
        new("National ID"),
        new("Passport"),
    ];

    public sealed class FakeDocumentType(string name)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string Name { get; set; } = name;
    }

    /// <summary>The departments, positions and document types that some employee uses.</summary>
    public HashSet<Guid> InUse { get; } = [];

    public const string ValidInvitationCode = "valid-invitation";

    /// <summary>The passwords defined by accepting an invitation, by email.</summary>
    public List<(string Email, string NewPassword)> Accepted { get; } = [];

    public bool Unreachable { get; set; }

    /// <summary>Errors on companies answer with an HTML page, as a proxy in front of the API would.</summary>
    public bool HtmlErrors { get; set; }

    /// <summary>Successful answers have no body at all, as when a proxy drops it.</summary>
    public bool EmptyBodies { get; set; }

    public HttpStatusCode HtmlErrorStatus { get; set; } = HttpStatusCode.Forbidden;

    /// <summary>The path and bearer token of each call, in order.</summary>
    public List<(string Method, string Path, string? Bearer)> Calls { get; } = [];

    public sealed class FakeCompany(string identifier, string name, string status)
    {
        public Guid Id { get; } = Guid.NewGuid();

        public string Identifier { get; } = identifier;

        public string Name { get; } = name;

        public string Status { get; set; } = status;
    }

    public sealed class FakeAccount(string role, string? company, bool mustChangePassword)
    {
        public string Role { get; } = role;

        public string? Company { get; } = company;

        public bool MustChangePassword { get; set; } = mustChangePassword;

        /// <summary>Whether the account has an employee record of its own.</summary>
        public bool HasEmployee { get; set; }

        public string Password { get; set; } = FakeApiState.Password;

        /// <summary>Raised each time the password changes; a token of an earlier version is rejected, as with the security stamp.</summary>
        public int SessionVersion { get; set; } = 1;

        /// <summary>The last token the simulated API issued to this account.</summary>
        public string? CurrentToken { get; set; }
    }
}

/// <summary>A web application wired to a simulated API, with clients that keep cookies and never follow redirects.</summary>
internal sealed partial class WebHarness : IAsyncDisposable
{
    private const string ApiToken = "api-token-value-1234567890";

    private readonly WebApplicationFactory<Program> _web;

    public WebHarness(Action<IServiceCollection>? configure = null)
    {
        _web = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Api:BaseUrl", "http://api.test");
            builder.ConfigureTestServices(services =>
            {
                services.ConfigureAll<HttpClientFactoryOptions>(options =>
                    options.HttpMessageHandlerBuilderActions.Add(handler =>
                        handler.PrimaryHandler = new FakeApi(State)));
                configure?.Invoke(services);
            });
        });
    }

    public FakeApiState State { get; } = new();

    public HttpClient CreateClient(string language = "en")
    {
        var client = _web.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = true,
        });
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd(language);

        return client;
    }

    public async Task<HttpClient> SignedInAsync(string email, string language = "en")
    {
        var client = CreateClient(language);
        var response = await PostFormAsync(client, "/login", "/login", new() { ["email"] = email, ["password"] = FakeApiState.Password });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        return client;
    }

    // Loads the page first, because the form carries the antiforgery token the endpoint requires.
    public static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client, string pagePath, string postPath, Dictionary<string, string> fields)
    {
        var page = await GetAsync(client, pagePath);
        var token = AntiforgeryToken().Match(page).Groups[1].Value;
        Assert.NotEmpty(token);
        fields["__RequestVerificationToken"] = token;

        return await client.PostAsync(postPath, new FormUrlEncodedContent(fields));
    }

    /// <summary>The page at a path, following redirects, as text.</summary>
    public static async Task<string> GetAsync(HttpClient client, string path) =>
        WebUtility.HtmlDecode((await GetFollowingAsync(client, path)).Body);

    public static async Task<(string Path, string Body)> GetFollowingAsync(HttpClient client, string path)
    {
        for (var hops = 0; hops < 5; hops++)
        {
            using var response = await client.GetAsync(path);
            if (response.StatusCode is not HttpStatusCode.Redirect)
            {
                return (path.Split('?')[0], await response.Content.ReadAsStringAsync());
            }

            path = response.Headers.Location!.OriginalString;
        }

        throw new InvalidOperationException("Too many redirects.");
    }

    public ValueTask DisposeAsync() => _web.DisposeAsync();

    [GeneratedRegex("name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"")]
    private static partial Regex AntiforgeryToken();

    private sealed class FakeApi(FakeApiState state) : HttpMessageHandler
    {
        private static readonly string[] AllowedWhilePasswordIsPending = ["/auth/me", "/auth/change-password"];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            if (state.Unreachable)
            {
                throw new HttpRequestException("Connection refused.");
            }

            var path = request.RequestUri!.AbsolutePath;
            var bearer = request.Headers.Authorization?.Parameter;
            state.Calls.Add((request.Method.Method, path, bearer));

            if (path == "/auth/login")
            {
                var login = await request.Content!.ReadFromJsonAsync<Login>(token);

                return state.Accounts.TryGetValue(login!.Email, out var known) && login.Password == known.Password
                    ? Json(new { tokenType = "Bearer", accessToken = IssueToken(login.Email, known), expiresIn = 3600 })
                    : new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (path == "/auth/forgot-password")
            {
                var asked = (await request.Content!.ReadFromJsonAsync<Forgot>(token))!.Email;
                if (!asked.Contains('@', StringComparison.Ordinal))
                {
                    return Problem(HttpStatusCode.BadRequest, "A valid email is required.");
                }

                state.RecoveryRequests.Add(asked);

                return new HttpResponseMessage(HttpStatusCode.Accepted)
                {
                    Content = JsonContent.Create(new { message = "If the account exists, an email with the next steps will be sent." }),
                };
            }

            if (path == "/auth/reset-password")
            {
                var reset = (await request.Content!.ReadFromJsonAsync<Reset>(token))!;
                if (reset.Token != FakeApiState.ValidResetCode || !state.Accounts.ContainsKey(reset.Email))
                {
                    return Problem(HttpStatusCode.BadRequest, "The link is invalid or expired.");
                }

                if (reset.NewPassword.Length < 8)
                {
                    return Problem(HttpStatusCode.BadRequest, "The password could not be reset.", "Passwords must be at least 8 characters.");
                }

                state.Resets.Add((reset.Email, reset.NewPassword));
                state.Accounts[reset.Email].Password = reset.NewPassword;

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (path == "/auth/accept-invitation")
            {
                var accept = (await request.Content!.ReadFromJsonAsync<Reset>(token))!;
                if (accept.Token != FakeApiState.ValidInvitationCode || state.Users.All(u => u.Email != accept.Email || u.Status != "Pending"))
                {
                    return Problem(HttpStatusCode.BadRequest, "The link is invalid or expired.");
                }

                if (accept.NewPassword.Length < 8)
                {
                    return Problem(HttpStatusCode.BadRequest, "The password could not be set.", "Passwords must be at least 8 characters.");
                }

                state.Accepted.Add((accept.Email, accept.NewPassword));
                state.Users.Single(u => u.Email == accept.Email).Status = "Active";

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (bearer is null || !bearer.StartsWith(ApiToken + ":", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            var identity = bearer[(ApiToken.Length + 1)..].Split('#');
            var email = identity[0];
            var version = identity.Length > 1 ? int.Parse(identity[1]) : 1;
            if (!state.Accounts.TryGetValue(email, out var account) || state.RejectedSessions.Contains(email) || account.SessionVersion != version)
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            }

            if (state.EmptyBodies)
            {
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            if (state.HtmlErrors && (path.StartsWith("/companies", StringComparison.Ordinal) || path.StartsWith("/users", StringComparison.Ordinal)))
            {
                return new HttpResponseMessage(state.HtmlErrorStatus)
                {
                    Content = new StringContent("<html>Forbidden</html>", System.Text.Encoding.UTF8, "text/html"),
                };
            }

            if (path == "/companies" || path.StartsWith("/companies/", StringComparison.Ordinal))
            {
                return account.MustChangePassword
                    ? Problem(HttpStatusCode.Forbidden, CoreHr.Contracts.Authentication.PasswordChangeProblem.Title)
                    : await CompaniesAsync(request, account, path, token);
            }

            if (account.MustChangePassword && !AllowedWhilePasswordIsPending.Contains(path))
            {
                return Problem(HttpStatusCode.Forbidden, CoreHr.Contracts.Authentication.PasswordChangeProblem.Title);
            }

            return path switch
            {
                "/auth/me" => Json(new
                {
                    email,
                    role = account.Role,
                    companyName = account.Company,
                    mustChangePassword = account.MustChangePassword,
                }),
                "/me/data-export" => account.HasEmployee ? PersonalDataFile() : new HttpResponseMessage(HttpStatusCode.NotFound),
                _ when path.StartsWith("/employees/", StringComparison.Ordinal) && path.EndsWith("/data-export", StringComparison.Ordinal) =>
                    account.Role == "Hr" ? PersonalDataFile() : new HttpResponseMessage(HttpStatusCode.Forbidden),
                "/auth/change-password" => await ChangePasswordAsync(request, email, account, token),
                "/company" => await ConfigurationAsync(request, account, token),
                _ when path == "/users" || path.StartsWith("/users/", StringComparison.Ordinal) => await UsersAsync(request, email, account, path, token),
                "/team" => TeamPage(request, account),
                _ when path == "/news" || path.StartsWith("/news/", StringComparison.Ordinal) => await NewsApiAsync(request, account, path, token),
                "/me" => await OwnProfileAsync(request, account, token),
                "/me/photo" => await OwnPhotoAsync(request, account, token),
                _ when path.StartsWith("/employees/", StringComparison.Ordinal) && path.EndsWith("/photo", StringComparison.Ordinal) => PhotoOf(request, account, path),
                "/org-chart" => account.Role == "PlatformAdmin" ? new HttpResponseMessage(HttpStatusCode.Forbidden) : Json(state.OrgChart),
                "/employees/import" or "/employees/import/template" => await ImportAsync(request, account, path, token),
                _ when path == "/employees" || path.StartsWith("/employees/", StringComparison.Ordinal) => await EmployeesAsync(request, account, path, token),
                _ when path == "/departments" || path.StartsWith("/departments/", StringComparison.Ordinal) => await DepartmentsAsync(request, account, path, token),
                _ when path == "/positions" || path.StartsWith("/positions/", StringComparison.Ordinal) => await PositionsAsync(request, account, path, token),
                _ when path == "/identity-document-types" || path.StartsWith("/identity-document-types/", StringComparison.Ordinal) => await DocumentTypesAsync(request, account, path, token),
                _ => new HttpResponseMessage(HttpStatusCode.NotFound),
            };
        }

        // A role without permission gets a plain 403, as the API gives.
        private async Task<HttpResponseMessage> UsersAsync(
            HttpRequestMessage request, string email, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role != "CompanyAdmin")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (path == "/users" && request.Method == HttpMethod.Get)
            {
                return Json(state.Users.Select(u => new { u.Id, u.Email, u.Role, u.Status }));
            }

            if (path == "/users/invitations" && request.Method == HttpMethod.Post)
            {
                var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Users.InviteUserRequest>(token))!;
                if (!body.Email.Contains('@'))
                {
                    return Problem(HttpStatusCode.BadRequest, "A valid email is required.");
                }

                if (body.Role is not ("CompanyAdmin" or "Hr" or "Manager" or "Employee"))
                {
                    return Problem(HttpStatusCode.BadRequest, "The role is not valid.", "Use CompanyAdmin, Hr, Manager or Employee.");
                }

                if (state.Users.Any(u => string.Equals(u.Email, body.Email, StringComparison.OrdinalIgnoreCase)) || state.Accounts.ContainsKey(body.Email))
                {
                    return Problem(HttpStatusCode.Conflict, "An account with this email already exists.");
                }

                var user = new FakeApiState.FakeUser(body.Email, body.Role, "Pending");
                state.Users.Add(user);
                if (state.MailFails)
                {
                    return Problem(HttpStatusCode.BadGateway, "The account was created but the invitation email could not be sent.");
                }

                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = JsonContent.Create(new { user.Id, user.Email, user.Role, user.Status }),
                };
            }

            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && parts[2] == "invitation" && request.Method == HttpMethod.Post)
            {
                var user = Guid.TryParse(parts[1], out var id) ? state.Users.FirstOrDefault(u => u.Id == id) : null;
                if (user is null)
                {
                    return Problem(HttpStatusCode.NotFound, "The account does not exist.");
                }

                if (user.Status != "Pending")
                {
                    return Problem(HttpStatusCode.Conflict, "The account already has a password.");
                }

                if (state.MailFails)
                {
                    return Problem(HttpStatusCode.BadGateway, "The invitation email could not be sent.");
                }

                state.Resends.Add(id);

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (parts.Length == 3 && parts[2] is "role" or "deactivation" && Guid.TryParse(parts[1], out var targetId))
            {
                var target = state.Users.FirstOrDefault(u => u.Id == targetId);
                if (target is null)
                {
                    return Problem(HttpStatusCode.NotFound, "The account does not exist.");
                }

                if (target.Status == "Deactivated")
                {
                    return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Users.UserProblem.DeactivatedTitle);
                }

                var newRole = parts[2] == "role"
                    ? (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Users.ChangeUserRoleRequest>(token))!.Role
                    : null;
                if (parts[2] == "role" && newRole is not ("CompanyAdmin" or "Hr" or "Manager" or "Employee"))
                {
                    return Problem(HttpStatusCode.BadRequest, "The role is not valid.", "Use CompanyAdmin, Hr, Manager or Employee.");
                }

                var leavesAdmin = target.Role == "CompanyAdmin" && target.Status == "Active" && newRole != "CompanyAdmin";
                if (leavesAdmin && !state.Users.Any(u => u.Id != target.Id && u.Role == "CompanyAdmin" && u.Status == "Active"))
                {
                    return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Users.UserProblem.LastCompanyAdminTitle);
                }

                if (parts[2] == "role")
                {
                    target.Role = newRole!;
                    state.RoleChanges.Add((target.Id, newRole!));
                }
                else
                {
                    target.Status = "Deactivated";
                    state.Deactivations.Add(target.Id);
                }

                // The new stamp ends the sessions of an account that acts on itself.
                if (string.Equals(target.Email, email, StringComparison.OrdinalIgnoreCase) && target.Status != "Pending")
                {
                    state.RejectedSessions.Add(email);
                }

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // A role without permission gets a plain 403, as the API gives.
        private async Task<HttpResponseMessage> ConfigurationAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, CancellationToken token)
        {
            if (account.Role != "CompanyAdmin")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var configuration = state.Configuration;
            if (request.Method == HttpMethod.Put)
            {
                var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Companies.UpdateCompanyConfigurationRequest>(token))!;
                string? invalid = null;
                if (string.IsNullOrWhiteSpace(body.Name))
                {
                    invalid = "The name is required.";
                }
                else if (TimeZoneInfo.GetSystemTimeZones().All(zone => zone.Id != body.TimeZone))
                {
                    invalid = "The time zone is not valid.";
                }
                else if (body.DefaultLanguage is not ("es" or "en"))
                {
                    invalid = "The language must be es or en.";
                }

                if (invalid is not null)
                {
                    return Problem(HttpStatusCode.BadRequest, "The configuration could not be saved.", invalid);
                }

                configuration.Name = body.Name;
                configuration.TimeZone = body.TimeZone;
                configuration.DefaultLanguage = body.DefaultLanguage;
            }

            return Json(new { configuration.Identifier, configuration.Name, configuration.TimeZone, configuration.DefaultLanguage });
        }

        // A role without permission gets a plain 403, as the API gives.
        private async Task<HttpResponseMessage> CompaniesAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role != "PlatformAdmin")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (path == "/companies" && request.Method == HttpMethod.Get)
            {
                return Json(state.Companies.Select(c => new { c.Id, c.Identifier, c.Name, c.Status, CreatedAt = DateTimeOffset.UtcNow }));
            }

            if (path == "/companies" && request.Method == HttpMethod.Post)
            {
                return Register((await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Companies.RegisterCompanyRequest>(token))!);
            }

            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 3 && request.Method == HttpMethod.Post && Guid.TryParse(parts[1], out var id))
            {
                var company = state.Companies.FirstOrDefault(c => c.Id == id);
                if (company is null)
                {
                    return Problem(HttpStatusCode.NotFound, "The company does not exist.");
                }

                company.Status = parts[2] == "suspend" ? "Suspended" : "Active";

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }

        // The rules of the real API that the screens depend on: duplicates are 409, any other bad data is 400.
        private HttpResponseMessage Register(CoreHr.Contracts.Companies.RegisterCompanyRequest body)
        {
            string? invalid = null;
            if (string.IsNullOrWhiteSpace(body.Identifier) || string.IsNullOrWhiteSpace(body.Name))
            {
                invalid = "The identifier and the name are required.";
            }
            else if (!body.AdminEmail.Contains('@'))
            {
                invalid = "The administrator email is not valid.";
            }
            else if (body.AdminPassword.Length < 8)
            {
                invalid = "The initial password is not valid.";
            }
            else if (body.DefaultLanguage is not ("es" or "en"))
            {
                invalid = "The language must be es or en.";
            }
            else if (TimeZoneInfo.GetSystemTimeZones().All(zone => zone.Id != body.TimeZone))
            {
                invalid = "The time zone is not valid.";
            }

            if (invalid is not null)
            {
                return Problem(HttpStatusCode.BadRequest, "The company could not be registered.", invalid);
            }

            if (state.Companies.Any(c => string.Equals(c.Identifier, body.Identifier, StringComparison.OrdinalIgnoreCase)))
            {
                return Problem(HttpStatusCode.Conflict, "A company with this identifier already exists.");
            }

            if (state.Accounts.ContainsKey(body.AdminEmail))
            {
                return Problem(HttpStatusCode.Conflict, "An account with this email already exists.");
            }

            var company = new FakeApiState.FakeCompany(body.Identifier, body.Name, "Active");
            state.Companies.Add(company);
            state.Accounts[body.AdminEmail] = new("CompanyAdmin", body.Name, true) { Password = body.AdminPassword };

            return new HttpResponseMessage(HttpStatusCode.Created)
            {
                Content = JsonContent.Create(new { company.Id, company.Identifier, company.Name, company.Status, CreatedAt = DateTimeOffset.UtcNow }),
            };
        }

        private static async Task<HttpResponseMessage> ChangePasswordAsync(
            HttpRequestMessage request, string email, FakeApiState.FakeAccount account, CancellationToken token)
        {
            var body = await request.Content!.ReadFromJsonAsync<ChangePassword>(token);
            if (body!.CurrentPassword != account.Password)
            {
                return Problem(HttpStatusCode.BadRequest, "The password could not be changed.", "Incorrect password.");
            }

            if (body.NewPassword.Length < 8 || body.NewPassword == body.CurrentPassword)
            {
                return Problem(HttpStatusCode.BadRequest, "The password could not be changed.", "The new password is not valid.");
            }

            account.Password = body.NewPassword;
            account.MustChangePassword = false;

            // The change replaces the stamp: the token it was made with stops working and the answer carries a new one.
            account.SessionVersion++;

            return Json(new { tokenType = "Bearer", accessToken = IssueToken(email, account), expiresIn = 1800 });
        }

        // The first token has the plain form; each later version adds its number, so the version can be told apart.
        private static string IssueToken(string email, FakeApiState.FakeAccount account)
        {
            account.CurrentToken = account.SessionVersion == 1
                ? $"{ApiToken}:{email}"
                : $"{ApiToken}:{email}#{account.SessionVersion}";

            return account.CurrentToken;
        }

        private HttpResponseMessage PersonalDataFile() =>
            new(HttpStatusCode.OK) { Content = new ByteArrayContent(state.PersonalData) };

        private async Task<HttpResponseMessage> ImportAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role != "Hr")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (path.EndsWith("/template", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(state.ImportTemplate) };
            }

            state.LastImport = await request.Content!.ReadAsByteArrayAsync(token);

            return new HttpResponseMessage(state.ImportAnswer)
            {
                Content = JsonContent.Create(state.ImportBody, state.ImportBody.GetType()),
            };
        }

        private async Task<HttpResponseMessage> EmployeesAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role != "Hr")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            FakeApiState.FakeEmployee? employee = null;
            if (path != "/employees")
            {
                var segments = path["/employees/".Length..].Split('/');
                employee = state.Employees.SingleOrDefault(e => e.Id == Guid.Parse(segments[0]));
                if (employee is null)
                {
                    return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.Employees.EmployeeProblem.NotFoundTitle);
                }

                if (segments is [_, "termination"] && request.Method == HttpMethod.Post)
                {
                    return await TerminateEmployeeAsync(request, employee, token);
                }

                if (segments is [_, "anonymization"] && request.Method == HttpMethod.Post)
                {
                    state.LastAnonymization = await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Employees.AnonymizationRequest>(token);
                    if (state.AnonymizationConflict is { } conflict)
                    {
                        return Problem(HttpStatusCode.Conflict, conflict);
                    }

                    employee.FirstName = "Anonymized";
                    employee.LastName = "employee";
                    employee.IsAnonymized = true;
                    employee.Version++;

                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                if (segments is [_, "rehire"] && request.Method == HttpMethod.Post)
                {
                    return await RehireEmployeeAsync(request, employee, token);
                }

                if (segments is [_, "history"])
                {
                    return Json(employee.History);
                }

                if (request.Method == HttpMethod.Get)
                {
                    return Json(Detail(employee));
                }
            }

            if (request.Method != HttpMethod.Get)
            {
                return await SaveEmployeeAsync(request, employee, token);
            }

            state.LastEmployeeQuery = request.RequestUri!.Query;
            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.RequestUri.Query);
            var name = query.TryGetValue("name", out var typed) ? typed.ToString() : string.Empty;
            var matching = state.Employees
                .Where(e => $"{e.FirstName} {e.LastName}".Contains(name, StringComparison.OrdinalIgnoreCase))
                .Where(e => !query.TryGetValue("departmentId", out var id) || e.DepartmentId == Guid.Parse(id.ToString()))
                .Where(e => !query.TryGetValue("positionId", out var id) || e.PositionId == Guid.Parse(id.ToString()))
                .Where(e => (e.TerminatedOn is not null) == (query.TryGetValue("status", out var status) && status == "terminated"))
                .ToList();
            var page = int.Parse(query["page"].ToString(), System.Globalization.CultureInfo.InvariantCulture);

            return Json(new CoreHr.Contracts.Employees.EmployeeListResponse(
                [.. matching.Skip((page - 1) * 20).Take(20).Select(e => new CoreHr.Contracts.Employees.EmployeeSummary(
                    e.Id,
                    e.FirstName,
                    e.LastName,
                    e.WorkEmail,
                    e.TerminatedOn is null ? state.Positions.Single(p => p.Id == e.PositionId).Name : null,
                    e.TerminatedOn is null ? state.Departments.Single(d => d.Id == e.DepartmentId).Name : null,
                    e.TerminatedOn is null ? e.DepartmentId : null,
                    e.TerminatedOn))],
                matching.Count,
                page,
                20));
        }

        private async Task<HttpResponseMessage> SaveEmployeeAsync(
            HttpRequestMessage request, FakeApiState.FakeEmployee? employee, CancellationToken token)
        {
            var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Employees.EmployeeRequest>(token))!;
            state.LastEffectiveFrom = body.EffectiveFrom;
            if (state.RejectedFields.Length > 0)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        title = CoreHr.Contracts.Employees.EmployeeProblem.InvalidTitle,
                        status = 400,
                        errors = state.RejectedFields.ToDictionary(field => field, _ => new[] { "Not valid." }),
                    }),
                };
            }

            var others = state.Employees.Where(other => other != employee).ToList();
            if (others.Any(o => o.DocumentTypeId == body.DocumentTypeId && o.DocumentNumber == body.DocumentNumber))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.DuplicateDocumentTitle);
            }

            if (others.Any(o => o.WorkEmail == body.WorkEmail))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.DuplicateWorkEmailTitle);
            }

            if (employee is not null && body.Version is null)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        title = CoreHr.Contracts.Employees.EmployeeProblem.InvalidTitle,
                        status = 400,
                        errors = new Dictionary<string, string[]> { ["version"] = ["The value is missing or not valid."] },
                    }),
                };
            }

            if (employee is not null && body.Version != employee.Version)
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.StaleTitle);
            }

            var manager = string.IsNullOrWhiteSpace(body.ManagerEmail)
                ? null
                : state.Employees.SingleOrDefault(e => string.Equals(e.WorkEmail, body.ManagerEmail.Trim(), StringComparison.OrdinalIgnoreCase));
            if (manager is null && !string.IsNullOrWhiteSpace(body.ManagerEmail))
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        title = CoreHr.Contracts.Employees.EmployeeProblem.InvalidTitle,
                        status = 400,
                        errors = new Dictionary<string, string[]> { ["manager"] = ["It does not exist."] },
                    }),
                };
            }

            if (manager is not null && (manager == employee || (employee is not null && manager.ManagerId == employee.Id)))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.ReportingCycleTitle);
            }

            var created = employee is null;
            if (employee is null)
            {
                employee = new(body.FirstName!, body.LastName!, body.WorkEmail!, body.PositionId!.Value, body.DepartmentId!.Value);
                state.Employees.Add(employee);
            }

            employee.FirstName = body.FirstName!;
            employee.LastName = body.LastName!;
            employee.DocumentTypeId = body.DocumentTypeId!.Value;
            employee.DocumentNumber = body.DocumentNumber!;
            employee.WorkEmail = body.WorkEmail!;
            employee.HireDate = body.HireDate!.Value;
            employee.PositionId = body.PositionId!.Value;
            employee.DepartmentId = body.DepartmentId!.Value;
            employee.Phone = body.Phone;
            employee.PersonalEmail = body.PersonalEmail;
            employee.Address = body.Address;
            employee.ManagerId = manager?.Id;
            employee.Version += created ? 0 : 1;

            return created
                ? new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(Detail(employee)) }
                : new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private async Task<HttpResponseMessage> TerminateEmployeeAsync(
            HttpRequestMessage request, FakeApiState.FakeEmployee employee, CancellationToken token)
        {
            var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Employees.TerminationRequest>(token))!;
            state.LastTermination = body;
            if (state.RejectedFields.Length > 0)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        title = CoreHr.Contracts.Employees.EmployeeProblem.InvalidTitle,
                        status = 400,
                        errors = state.RejectedFields.ToDictionary(field => field, _ => new[] { "Not valid." }),
                    }),
                };
            }

            if (body.Version != employee.Version)
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.StaleTitle);
            }

            if (employee.TerminatedOn is not null)
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.TerminatedTitle);
            }

            employee.TerminatedOn = body.TerminatedOn;
            employee.Version++;
            employee.History.Insert(0, new(body.TerminatedOn!.Value, string.Empty, string.Empty, null, "termination", body.Reason));

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private async Task<HttpResponseMessage> OwnPhotoAsync(HttpRequestMessage request, FakeApiState.FakeAccount account, CancellationToken token)
        {
            if (account.Role != "Employee")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (state.Own is null)
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.Employees.EmployeeProblem.NotFoundTitle);
            }

            if (request.Method == HttpMethod.Delete)
            {
                state.PhotoRemovals++;
                state.Own = state.Own with { HasPhoto = false };

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            state.LastPhoto = await request.Content!.ReadAsByteArrayAsync(token);
            if (state.OwnPhotoAnswer != HttpStatusCode.NoContent)
            {
                return Problem(state.OwnPhotoAnswer, state.OwnPhotoProblem ?? "Refused.");
            }

            state.Own = state.Own with { HasPhoto = true };

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private HttpResponseMessage PhotoOf(HttpRequestMessage request, FakeApiState.FakeAccount account, string path)
        {
            if (account.Role == "PlatformAdmin")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var id = Guid.Parse(path.Split('/')[2]);
            if (!state.Photos.TryGetValue(id, out var photo))
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.Employees.EmployeeProblem.NotFoundTitle);
            }

            state.LastIfNoneMatch = request.Headers.IfNoneMatch.ToString();
            var response = new HttpResponseMessage(state.LastIfNoneMatch == photo.ETag ? HttpStatusCode.NotModified : HttpStatusCode.OK);
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(photo.ETag);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                response.Content = new ByteArrayContent(photo.Data);
                response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(photo.ContentType);
            }

            return response;
        }

        private async Task<HttpResponseMessage> OwnProfileAsync(HttpRequestMessage request, FakeApiState.FakeAccount account, CancellationToken token)
        {
            if (account.Role != "Employee")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            if (state.Own is null)
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.Employees.EmployeeProblem.NotFoundTitle);
            }

            if (request.Method == HttpMethod.Get)
            {
                return Json(state.Own);
            }

            var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Employees.ContactRequest>(token))!;
            state.LastContact = body;
            if (state.RejectedFields.Length > 0)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        title = CoreHr.Contracts.Employees.EmployeeProblem.InvalidTitle,
                        status = 400,
                        errors = state.RejectedFields.ToDictionary(field => field, _ => new[] { "Not valid." }),
                    }),
                };
            }

            if (state.OwnConflict is { } conflict)
            {
                return Problem(HttpStatusCode.Conflict, conflict);
            }

            state.Own = state.Own with { Phone = body.Phone, PersonalEmail = body.PersonalEmail, Address = body.Address, Version = state.Own.Version + 1 };

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private async Task<HttpResponseMessage> NewsApiAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role == "PlatformAdmin" || (request.Method != HttpMethod.Get && account.Role != "CompanyAdmin"))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (request.Method != HttpMethod.Get)
            {
                return await NewsWriteAsync(request, parts, token);
            }

            if (parts.Length == 1)
            {
                var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.RequestUri!.Query);
                var page = query.TryGetValue("page", out var typed) ? int.Parse(typed.ToString(), System.Globalization.CultureInfo.InvariantCulture) : 1;
                var items = state.News.Skip((page - 1) * 20).Take(20).Select(news => new CoreHr.Contracts.News.NewsSummaryResponse(
                    news.Id, news.Title, news.Body.Length > 200 ? news.Body[..200] : news.Body, news.Body.Length > 200, news.CreatedAt, state.NewsImages.ContainsKey(news.Id)));

                return Json(new CoreHr.Contracts.News.NewsListResponse([.. items], state.News.Count, page, 20));
            }

            var found = Guid.TryParse(parts[1], out var id) ? state.News.FirstOrDefault(news => news.Id == id) : null;
            if (found is null)
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.News.NewsProblem.NotFoundTitle);
            }

            if (parts.Length == 2)
            {
                return Json(found with { HasImage = state.NewsImages.ContainsKey(id) });
            }

            if (!state.NewsImages.TryGetValue(id, out var image))
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.News.NewsProblem.NotFoundTitle);
            }

            state.LastIfNoneMatch = request.Headers.IfNoneMatch.ToString();
            var response = new HttpResponseMessage(state.LastIfNoneMatch == image.ETag ? HttpStatusCode.NotModified : HttpStatusCode.OK);
            response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(image.ETag);
            if (response.StatusCode == HttpStatusCode.OK)
            {
                response.Content = new ByteArrayContent(image.Data);
                response.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(image.ContentType);
            }

            return response;
        }

        private async Task<HttpResponseMessage> NewsWriteAsync(HttpRequestMessage request, string[] parts, CancellationToken token)
        {
            Guid? id = parts.Length > 1 && Guid.TryParse(parts[1], out var parsed) ? parsed : null;
            var found = id is { } known ? state.News.FirstOrDefault(news => news.Id == known) : null;

            if (parts.Length > 1 && found is null)
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.News.NewsProblem.NotFoundTitle);
            }

            if (parts.Length == 3)
            {
                if (request.Method == HttpMethod.Delete)
                {
                    state.NewsImageRemovals.Add(found!.Id);
                    state.NewsImages.Remove(found.Id);

                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }

                var data = await request.Content!.ReadAsByteArrayAsync(token);
                if (state.NextNewsImageRefusal is { } imageRefusal)
                {
                    state.NextNewsImageRefusal = null;

                    return Problem(imageRefusal.Status, imageRefusal.Title);
                }

                state.NewsImageUploads.Add((found!.Id, data));
                state.NewsImages[found.Id] = ("image/png", data, "\"v" + state.NewsImageUploads.Count + "\"");

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            if (request.Method == HttpMethod.Delete)
            {
                state.NewsDeletions.Add(found!.Id);
                state.News.Remove(found);
                state.NewsImages.Remove(found.Id);

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            var body = await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.News.NewsRequest>(token);
            state.NewsWrites.Add((found?.Id, body!));
            if (state.NextNewsRefusal is { } refusal)
            {
                state.NextNewsRefusal = null;

                return new HttpResponseMessage(refusal.Status)
                {
                    Content = JsonContent.Create(new
                    {
                        title = refusal.Title,
                        status = (int)refusal.Status,
                        errors = refusal.Fields.ToDictionary(field => field, _ => new[] { "invalid" }),
                    }),
                };
            }

            if (found is null)
            {
                var created = new CoreHr.Contracts.News.NewsResponse(
                    Guid.NewGuid(), body!.Title, body.Body, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 1, false);
                state.News.Insert(0, created);

                return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(created) };
            }

            state.News[state.News.IndexOf(found)] = found with
            {
                Title = body!.Title, Body = body.Body, Version = found.Version + 1, UpdatedAt = DateTimeOffset.UtcNow,
            };

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private HttpResponseMessage TeamPage(HttpRequestMessage request, FakeApiState.FakeAccount account)
        {
            if (account.Role != "Manager")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.RequestUri!.Query);
            var page = query.TryGetValue("page", out var typed) ? int.Parse(typed.ToString(), System.Globalization.CultureInfo.InvariantCulture) : 1;

            return Json(new CoreHr.Contracts.Employees.TeamListResponse(
                [.. state.Team.Skip((page - 1) * 20).Take(20)], state.Team.Count, page, 20));
        }

        private async Task<HttpResponseMessage> RehireEmployeeAsync(
            HttpRequestMessage request, FakeApiState.FakeEmployee employee, CancellationToken token)
        {
            var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Employees.RehireRequest>(token))!;
            state.LastRehire = body;
            if (employee.IsAnonymized)
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.AnonymizedTitle);
            }
            if (state.RejectedFields.Length > 0)
            {
                return new HttpResponseMessage(HttpStatusCode.BadRequest)
                {
                    Content = JsonContent.Create(new
                    {
                        title = CoreHr.Contracts.Employees.EmployeeProblem.InvalidTitle,
                        status = 400,
                        errors = state.RejectedFields.ToDictionary(field => field, _ => new[] { "Not valid." }),
                    }),
                };
            }

            if (body.Version != employee.Version)
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.StaleTitle);
            }

            if (employee.TerminatedOn is null)
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Employees.EmployeeProblem.NotTerminatedTitle);
            }

            var manager = state.Employees.SingleOrDefault(e => string.Equals(e.WorkEmail, body.ManagerEmail, StringComparison.OrdinalIgnoreCase));
            if (employee.TerminatedOn == body.RehiredOn)
            {
                employee.History.RemoveAll(entry => entry.Kind == CoreHr.Contracts.Employees.EmployeeHistoryEntry.TerminationKind);
            }

            employee.TerminatedOn = null;
            employee.PositionId = body.PositionId!.Value;
            employee.DepartmentId = body.DepartmentId!.Value;
            employee.ManagerId = manager?.Id;
            employee.Version++;
            employee.History.Insert(0, new(
                body.RehiredOn!.Value,
                state.Positions.Single(p => p.Id == body.PositionId).Name,
                state.Departments.Single(d => d.Id == body.DepartmentId).Name,
                manager is null ? null : $"{manager.FirstName} {manager.LastName}"));

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private CoreHr.Contracts.Employees.EmployeeResponse Detail(FakeApiState.FakeEmployee e)
        {
            var manager = state.Employees.SingleOrDefault(other => other.Id == e.ManagerId);

            return new(e.Id, e.FirstName, e.LastName, e.DocumentTypeId, e.DocumentNumber, e.WorkEmail, e.HireDate, e.PositionId,
                e.DepartmentId, e.Phone, e.PersonalEmail, e.Address, e.Version, manager?.WorkEmail,
                manager is null ? null : $"{manager.FirstName} {manager.LastName}", state.Today, e.TerminatedOn, IsAnonymized: e.IsAnonymized);
        }

        private async Task<HttpResponseMessage> DepartmentsAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role != "Hr")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var departments = state.Departments;
            bool Taken(string name, Guid? parentId, Guid? except) =>
                departments.Any(d => d.Id != except && d.ParentId == parentId && string.Equals(d.Name, name.Trim(), StringComparison.OrdinalIgnoreCase));

            if (path == "/departments" && request.Method == HttpMethod.Get)
            {
                return Json(departments.OrderBy(d => d.Name, StringComparer.InvariantCultureIgnoreCase).Select(d => new { d.Id, d.Name, d.ParentId }));
            }

            if (path == "/departments" && request.Method == HttpMethod.Post)
            {
                var body = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Departments.DepartmentRequest>(token))!;
                if (string.IsNullOrWhiteSpace(body.Name) || body.Name.Trim().Length > 100)
                {
                    return Problem(HttpStatusCode.BadRequest, CoreHr.Contracts.Departments.DepartmentProblem.InvalidNameTitle);
                }

                if (body.ParentId is { } parent && departments.All(d => d.Id != parent))
                {
                    return Problem(HttpStatusCode.BadRequest, CoreHr.Contracts.Departments.DepartmentProblem.ParentNotFoundTitle);
                }

                if (Taken(body.Name, body.ParentId, null))
                {
                    return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Departments.DepartmentProblem.DuplicateNameTitle);
                }

                var created = new FakeApiState.FakeDepartment(body.Name.Trim(), body.ParentId);
                departments.Add(created);

                return new HttpResponseMessage(HttpStatusCode.Created)
                {
                    Content = JsonContent.Create(new { created.Id, created.Name, created.ParentId }),
                };
            }

            if (!Guid.TryParse(path["/departments/".Length..], out var id))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            var department = departments.FirstOrDefault(d => d.Id == id);
            if (department is null)
            {
                return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.Departments.DepartmentProblem.NotFoundTitle);
            }

            if (request.Method == HttpMethod.Delete)
            {
                if (state.InUse.Contains(id))
                {
                    return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Departments.DepartmentProblem.InUseTitle);
                }

                if (departments.Any(d => d.ParentId == id))
                {
                    return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Departments.DepartmentProblem.HasChildrenTitle);
                }

                departments.Remove(department);

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            var update = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Departments.DepartmentRequest>(token))!;
            if (string.IsNullOrWhiteSpace(update.Name) || update.Name.Trim().Length > 100)
            {
                return Problem(HttpStatusCode.BadRequest, CoreHr.Contracts.Departments.DepartmentProblem.InvalidNameTitle);
            }

            if (update.ParentId is { } newParent && departments.All(d => d.Id != newParent))
            {
                return Problem(HttpStatusCode.BadRequest, CoreHr.Contracts.Departments.DepartmentProblem.ParentNotFoundTitle);
            }

            // The same rule as the API: the new parent cannot be the department or one of its descendants.
            bool Cycle(Guid? candidate)
            {
                for (var steps = 0; candidate is { } c && steps <= departments.Count; steps++)
                {
                    if (c == id)
                    {
                        return true;
                    }

                    candidate = departments.FirstOrDefault(d => d.Id == c)?.ParentId;
                }

                return false;
            }

            if (update.ParentId != department.ParentId && Cycle(update.ParentId))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Departments.DepartmentProblem.CycleTitle);
            }

            if (Taken(update.Name, update.ParentId, id))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Departments.DepartmentProblem.DuplicateNameTitle);
            }

            department.Name = update.Name.Trim();
            department.ParentId = update.ParentId;

            return new HttpResponseMessage(HttpStatusCode.NoContent);
        }

        private async Task<HttpResponseMessage> PositionsAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            if (account.Role != "Hr")
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var positions = state.Positions;
            if (path == "/positions" && request.Method == HttpMethod.Get)
            {
                return Json(positions.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).Select(p => new { p.Id, p.Name }));
            }

            FakeApiState.FakePosition? position = null;
            if (path != "/positions")
            {
                position = positions.FirstOrDefault(p => path == $"/positions/{p.Id}");
                if (position is null)
                {
                    return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.Positions.PositionProblem.NotFoundTitle);
                }

                if (request.Method == HttpMethod.Delete)
                {
                    if (state.InUse.Contains(position.Id))
                    {
                        return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Positions.PositionProblem.InUseTitle);
                    }

                    positions.Remove(position);

                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
            }

            var name = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.Positions.PositionRequest>(token))!.Name?.Trim() ?? "";
            if (name.Length is 0 or > 100)
            {
                return Problem(HttpStatusCode.BadRequest, CoreHr.Contracts.Positions.PositionProblem.InvalidNameTitle);
            }

            if (positions.Any(p => p != position && string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.Positions.PositionProblem.DuplicateNameTitle);
            }

            if (position is not null)
            {
                position.Name = name;

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            var created = new FakeApiState.FakePosition(name);
            positions.Add(created);

            return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new { created.Id, created.Name }) };
        }

        private async Task<HttpResponseMessage> DocumentTypesAsync(
            HttpRequestMessage request, FakeApiState.FakeAccount account, string path, CancellationToken token)
        {
            const string root = "/identity-document-types";
            var reading = request.Method == HttpMethod.Get;
            if (account.Role != "CompanyAdmin" && !(reading && account.Role == "Hr"))
            {
                return new HttpResponseMessage(HttpStatusCode.Forbidden);
            }

            var types = state.DocumentTypes;
            if (reading)
            {
                return Json(types.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).Select(t => new { t.Id, t.Name }));
            }

            FakeApiState.FakeDocumentType? type = null;
            if (path != root)
            {
                type = types.FirstOrDefault(t => path == $"{root}/{t.Id}");
                if (type is null)
                {
                    return Problem(HttpStatusCode.NotFound, CoreHr.Contracts.DocumentTypes.DocumentTypeProblem.NotFoundTitle);
                }

                if (request.Method == HttpMethod.Delete)
                {
                    if (state.InUse.Contains(type.Id))
                    {
                        return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.DocumentTypes.DocumentTypeProblem.InUseTitle);
                    }

                    types.Remove(type);

                    return new HttpResponseMessage(HttpStatusCode.NoContent);
                }
            }

            var name = (await request.Content!.ReadFromJsonAsync<CoreHr.Contracts.DocumentTypes.DocumentTypeRequest>(token))!.Name?.Trim() ?? "";
            if (name.Length is 0 or > 100)
            {
                return Problem(HttpStatusCode.BadRequest, CoreHr.Contracts.DocumentTypes.DocumentTypeProblem.InvalidNameTitle);
            }

            if (types.Any(t => t != type && string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                return Problem(HttpStatusCode.Conflict, CoreHr.Contracts.DocumentTypes.DocumentTypeProblem.DuplicateNameTitle);
            }

            if (type is not null)
            {
                type.Name = name;

                return new HttpResponseMessage(HttpStatusCode.NoContent);
            }

            var created = new FakeApiState.FakeDocumentType(name);
            types.Add(created);

            return new HttpResponseMessage(HttpStatusCode.Created) { Content = JsonContent.Create(new { created.Id, created.Name }) };
        }

        private static HttpResponseMessage Json(object body) => new(HttpStatusCode.OK) { Content = JsonContent.Create(body) };

        private static HttpResponseMessage Problem(HttpStatusCode status, string title, string? detail = null) =>
            new(status) { Content = JsonContent.Create(new { title, detail, status = (int)status }) };

        private sealed record Login(string Email, string Password);

        private sealed record ChangePassword(string CurrentPassword, string NewPassword);

        private sealed record Forgot(string Email);

        private sealed record Reset(string Email, string Token, string NewPassword);
    }
}
