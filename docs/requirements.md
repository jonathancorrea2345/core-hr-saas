# Core HR SaaS: Requirements (v1)

Status: **Approved** (2026-12-05)

## 1. Vision and scope

A multi-tenant SaaS where companies of any country manage their employees and organizational structure.

**In scope:** company registration and settings, users and roles, employees, organizational structure, org chart.

**Out of scope for v1:** time off, payroll, attendance, billing and subscription plans, recruiting, performance reviews, company-defined roles, country-specific rules and custom fields.

**Constraints:** .NET (web project and API), PostgreSQL, Clean Architecture, spec-driven development.

## 2. Roles

Roles are fixed.

| Role | Responsibility |
|---|---|
| Platform Admin | Manages companies. Has no access to employee data. |
| Company Admin | Configures the company; manages users and roles. |
| HR | Manages employees and organizational structure. |
| Manager | Views work data of their team. |
| Employee | Views own profile and org chart; edits own contact data. |

## 3. Functional requirements

### Companies

**FR-01 Register a company** (Platform Admin)
- Registration is manual; there is no self-service sign-up.
- A new company has a name, time zone, default language and one initial Company Admin.
- A duplicated company identifier is rejected.

**FR-02 Suspend or reactivate a company** (Platform Admin)
- Users of a suspended company cannot sign in. Its data is preserved.

**FR-03 Configure the company** (Company Admin)
- Name, time zone, default language and identity document types are editable.

### Users and access

**FR-04 Invite users** (Company Admin)
- A user account belongs to exactly one company.
- The invitee receives an expiring, single-use link to set a password.

**FR-05 Authenticate**
- Users can sign in, sign out and recover their password.
- Failed sign-in does not reveal whether the account exists.

**FR-06 Manage roles and access** (Company Admin)
- Roles can be assigned and users deactivated.
- A company always keeps at least one active Company Admin.

### Employees

**FR-07 Create an employee** (HR)
- Required: first name, last name, document type and number, work email, hire date, position, department.
- Document (type and number) and work email are unique within a company.
- An employee can exist without a user account.

**FR-08 Edit an employee** (HR; Employee for own contact data only)
- Changes to position, department or manager are kept in history with their effective date.

**FR-09 Terminate and rehire** (HR)
- Termination records date and reason; the record is never physically deleted.
- Terminating an employee with direct reports requires reassigning them.

**FR-10 Search employees**
- Filter by name, department, position and status, with pagination.
- Each role only sees the data it is allowed to see.

**FR-15 Import employees from CSV** (HR)
- A downloadable template defines the columns; the same validations as FR-07 and FR-13 apply.
- Departments and positions must already exist. Managers are referenced by work email and may appear in the same file.
- Errors are reported per row. If any row fails, nothing is imported.

### Organizational structure

**FR-11 Manage departments** (HR)
- Departments form a hierarchy without cycles.
- A department with active employees or sub-departments cannot be removed.

**FR-12 Manage positions** (HR)
- A position in use cannot be removed.

**FR-13 Assign managers** (HR)
- Each employee has at most one direct manager.
- Self-management and circular reporting lines are rejected.

### Org chart

**FR-14 View the org chart** (all company roles)
- Built from reporting lines, showing name and position of active employees.
- Nodes can be expanded and collapsed, and a person can be searched.

## 4. Non-functional requirements

- **NFR-01 Tenant isolation:** no request can read or change another company's data. Covered by automated tests.
- **NFR-02 Security:** HTTPS only, hashed passwords, authorization enforced by the API.
- **NFR-03 Audit:** changes to employees, roles and company settings record who, when and what.
- **NFR-04 Privacy:** GDPR as the reference: access, export and anonymization of personal data. Legal compliance per market must be reviewed separately.
- **NFR-05 Localization:** UI and system emails in Spanish and English.
- **NFR-06 Time:** timestamps stored in UTC and shown in the company time zone; calendar dates (such as hire date) have no time zone.
- **NFR-07 Performance:** lists and org chart respond in under 2 seconds with 5,000 employees per company.
- **NFR-08 Responsive:** the web app is usable on desktop, tablet and phone screens.