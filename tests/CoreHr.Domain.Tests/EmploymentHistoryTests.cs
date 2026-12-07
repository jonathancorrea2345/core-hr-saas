using CoreHr.Domain.Companies;
using CoreHr.Domain.Employees;

namespace CoreHr.Domain.Tests;

public class EmploymentHistoryTests
{
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Employee = Guid.NewGuid();
    private static readonly DateOnly Hired = new(2026, 3, 1);
    private static readonly DateOnly Today = new(2026, 12, 7);

    private static readonly EmploymentSituation Assistant = new(Guid.NewGuid(), "Assistant", Guid.NewGuid(), "Operations", null);
    private static readonly EmploymentSituation Analyst = Assistant with { PositionId = Guid.NewGuid(), PositionName = "Analyst" };
    private static readonly EmploymentSituation Lead = Assistant with { PositionId = Guid.NewGuid(), PositionName = "Lead" };

    private static EmploymentHistory Started(DateOnly? on = null) =>
        new([EmployeeAssignment.Initial(Tenant, Employee, on ?? Hired, Assistant)]);

    private static (DateOnly, string)[] Read(EmploymentHistory history) =>
        [.. history.Entries.Select(entry => (entry.EffectiveFrom, entry.PositionName))];

    [Fact]
    public void The_initial_entry_holds_the_whole_situation_from_the_hire_date()
    {
        var manager = Guid.NewGuid();

        var entry = EmployeeAssignment.Initial(Tenant, Employee, Hired, Assistant with { ManagerId = manager });

        Assert.NotEqual(Guid.Empty, entry.Id);
        Assert.Equal((Tenant, Employee, Hired), (entry.TenantId, entry.EmployeeId, entry.EffectiveFrom));
        Assert.Equal((Assistant.PositionId, "Assistant", Assistant.DepartmentId, "Operations", manager),
            (entry.PositionId, entry.PositionName, entry.DepartmentId, entry.DepartmentPath, entry.ManagerId));
    }

    public static TheoryData<EmploymentSituation> Changed => new()
    {
        Analyst,
        Assistant with { DepartmentId = Guid.NewGuid(), DepartmentPath = "Finance" },
        Assistant with { ManagerId = Guid.NewGuid() },
    };

    [Theory]
    [MemberData(nameof(Changed))]
    public void A_change_of_position_department_or_manager_adds_an_entry(EmploymentSituation situation)
    {
        var history = Started();

        var change = history.Record(situation, new DateOnly(2026, 6, 1), Today);

        Assert.Equal(2, history.Entries.Count);
        Assert.Same(history.Entries[1], change.Added);
        Assert.Null(change.Removed);
        Assert.Equal((new DateOnly(2026, 6, 1), Employee, Tenant),
            (change.Added!.EffectiveFrom, change.Added.EmployeeId, change.Added.TenantId));
    }

    [Fact]
    public void Entries_are_kept_from_the_oldest_to_the_newest_whatever_order_they_come_in()
    {
        var history = Started();
        history.Record(Analyst, new DateOnly(2026, 6, 1), Today);

        var reloaded = new EmploymentHistory([history.Entries[1], history.Entries[0]]);

        Assert.Equal(Read(history), Read(reloaded));
    }

    [Fact]
    public void The_same_situation_records_nothing_even_with_a_date_that_would_not_be_accepted()
    {
        var history = Started();

        // A position renamed meanwhile is not a change of position.
        var change = history.Record(Assistant with { PositionName = "Aide" }, Today.AddDays(5), Today);

        Assert.False(history.Changes(Assistant with { PositionName = "Aide" }));
        Assert.Equal(new HistoryChange(), change);
        Assert.Equal([(Hired, "Assistant")], Read(history));
    }

    [Theory]
    [InlineData("2026-12-08", false)] // tomorrow
    [InlineData("2026-12-07", true)] // today
    [InlineData("2026-06-01", true)] // the day of the last entry
    [InlineData("2026-05-31", false)] // before the last entry
    [InlineData("2026-02-28", false)] // before the hire date
    public void A_date_goes_from_the_last_entry_to_today(string date, bool accepted)
    {
        var history = Started();
        history.Record(Analyst, new DateOnly(2026, 6, 1), Today);
        var effectiveFrom = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(accepted, history.Accepts(effectiveFrom, Today));
        if (!accepted)
        {
            Assert.Throws<InvalidOperationException>(() => history.Record(Lead, effectiveFrom, Today));
            Assert.Equal(2, history.Entries.Count);
        }
    }

    [Fact]
    public void Another_change_on_the_date_of_the_last_entry_replaces_it()
    {
        var history = Started();
        history.Record(Analyst, new DateOnly(2026, 6, 1), Today);

        var change = history.Record(Lead, new DateOnly(2026, 6, 1), Today);

        Assert.Equal(new HistoryChange(), change);
        Assert.Equal([(Hired, "Assistant"), (new DateOnly(2026, 6, 1), "Lead")], Read(history));
        Assert.Equal(Lead.PositionId, history.Entries[1].PositionId);
    }

    [Fact]
    public void Going_back_on_the_same_date_removes_the_last_entry()
    {
        var history = Started();
        var mistake = history.Record(Analyst, new DateOnly(2026, 6, 1), Today).Added;

        var change = history.Record(Assistant, new DateOnly(2026, 6, 1), Today);

        Assert.Same(mistake, change.Removed);
        Assert.Null(change.Added);
        Assert.Equal([(Hired, "Assistant")], Read(history));
    }

    [Fact]
    public void The_initial_entry_is_corrected_on_the_hire_date_and_never_removed()
    {
        var history = Started();

        var change = history.Record(Analyst, Hired, Today);

        Assert.Equal(new HistoryChange(), change);
        Assert.Equal([(Hired, "Analyst")], Read(history));
    }

    [Theory]
    [InlineData("2026-12-07")] // the default, before the hire date
    [InlineData("2026-01-01")]
    public void Someone_not_yet_hired_has_only_the_initial_entry_corrected(string date)
    {
        var start = new DateOnly(2027, 1, 15);
        var history = Started(start);
        var effectiveFrom = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);

        var accepted = history.Accepts(effectiveFrom, Today);
        var change = history.Record(Analyst, effectiveFrom, Today);

        Assert.True(accepted);
        Assert.Equal(new HistoryChange(), change);
        Assert.Equal([(start, "Analyst")], Read(history));
    }

    [Fact]
    public void Correcting_the_hire_date_moves_the_initial_entry()
    {
        var history = Started();

        history.StartOn(new DateOnly(2027, 2, 1));

        Assert.Equal([(new DateOnly(2027, 2, 1), "Assistant")], Read(history));
    }

    [Theory]
    [InlineData("2026-05-31", true)]
    [InlineData("2026-06-01", false)] // two entries cannot share a date
    [InlineData("2026-07-01", false)]
    public void The_hire_date_stays_before_the_first_change(string date, bool allowed)
    {
        var history = Started();
        history.Record(Analyst, new DateOnly(2026, 6, 1), Today);
        var hireDate = DateOnly.Parse(date, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(allowed, history.CanStartOn(hireDate));
        if (!allowed)
        {
            Assert.Throws<InvalidOperationException>(() => history.StartOn(hireDate));
            Assert.Equal(Hired, history.Entries[0].EffectiveFrom);
        }
    }

    [Fact]
    public void A_history_has_at_least_the_initial_entry() =>
        Assert.Throws<ArgumentException>(() => new EmploymentHistory([]));

    [Theory]
    [InlineData("America/Bogota", "2026-12-06")]
    [InlineData("Europe/Madrid", "2026-12-07")]
    public void Today_is_the_day_of_the_company(string timeZone, string expected)
    {
        var company = Company.Create("andina", "Andina", timeZone, "es", DateTimeOffset.UtcNow);

        var today = company.Today(new DateTimeOffset(2026, 12, 7, 3, 0, 0, TimeSpan.Zero));

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), today);
    }

    [Theory]
    [InlineData(2026, 3, 1)] // a correction on the date of the entry
    [InlineData(2027, 1, 1)] // someone not hired yet
    public void Correcting_an_entry_keeps_the_names_of_what_did_not_change(int year, int month, int day)
    {
        var hired = new DateOnly(year, month, day);
        var history = Started(hired);
        var renamed = Assistant with { PositionName = "Helper", DepartmentPath = "Logistics", ManagerId = Guid.NewGuid() };

        history.Record(renamed, hired, Today);

        var entry = Assert.Single(history.Entries);
        Assert.Equal(("Assistant", "Operations", renamed.ManagerId), (entry.PositionName, entry.DepartmentPath, entry.ManagerId));
    }

    [Fact]
    public void A_correction_takes_the_names_of_what_does_change()
    {
        var history = Started();

        history.Record(Assistant with { DepartmentId = Guid.NewGuid(), DepartmentPath = "Finance", PositionName = "Helper" }, Hired, Today);

        var entry = Assert.Single(history.Entries);
        Assert.Equal(("Assistant", "Finance"), (entry.PositionName, entry.DepartmentPath));
    }

    // A company that moves its time zone west can be a day behind what it already recorded.
    [Fact]
    public void An_entry_dated_after_today_can_still_be_followed_on_its_own_day()
    {
        var history = Started();
        history.Record(Analyst, Today, Today);
        var yesterday = Today.AddDays(-1);

        Assert.Equal(Today, history.LatestDay(yesterday));
        Assert.True(history.Accepts(Today, yesterday));
        Assert.False(history.Accepts(yesterday, yesterday));
        Assert.False(history.Accepts(Today.AddDays(1), yesterday));
        Assert.Equal(Today.AddDays(1), history.LatestDay(Today.AddDays(1)));
    }
}
