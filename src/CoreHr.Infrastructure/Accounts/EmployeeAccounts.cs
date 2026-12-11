using CoreHr.Domain.Employees;

namespace CoreHr.Infrastructure.Accounts;

public static class EmployeeAccounts
{
    /// <summary>
    /// The accounts of an employee: those linked to them, and those nobody is linked to that carry their work email. One
    /// linked to someone else is theirs, whatever its email.
    /// </summary>
    public static IQueryable<Account> OfEmployee(this IQueryable<Account> accounts, Employee employee)
    {
        var id = employee.Id;
        var email = employee.WorkEmail.ToUpperInvariant();

        return accounts.Where(account => account.EmployeeId == id || (account.EmployeeId == null && account.NormalizedEmail == email));
    }
}
