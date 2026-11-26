# University Management System

A local C# and Avalonia desktop app for university administration. The application keeps its SQLite database on the current computer and creates one administrator account the first time it runs. It does not include sample student, faculty, or finance records.

## Run from source

Install the .NET 10 SDK, then run:

```sh
dotnet run --project UniversityManagementSystem.csproj
```

On first launch, create the administrator username and password, and choose the three-letter currency code used for student fees and faculty salaries. Passwords are stored as salted PBKDF2 hashes. Use **Settings** to change your password and **Sign out** to return to the login screen.

The administrator can issue a one-time claim code from **Accounts** for an existing faculty or student record. Give the code to the account holder so they can choose their username and password through **Claim account or reset password**. Codes expire after seven days. The administrator can also issue password reset codes and disable accounts.

Teachers manage attendance, exams, and marks for their assigned classes in active terms and can prepare exams for upcoming terms. Students can view their own enrollments, attendance, and tuition records. Term completion releases exam marks and calculated grades to students.

## Publish self-contained desktop builds

Run these commands from the project directory. The runtime is included in each output, so desktop installations do not need a separate .NET runtime.

```sh
dotnet publish UniversityManagementSystem.csproj -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/linux-x64
dotnet publish UniversityManagementSystem.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o artifacts/win-x64
```

On Linux, start `artifacts/linux-x64/UniversityManagementSystem`. On Windows, start `artifacts/win-x64/UniversityManagementSystem.exe`.

## Local data

The database file is shown in **Settings**.

Roles govern access within the desktop app. The operating system controls access to the SQLite file.

- Linux uses `~/.local/share/UniversityManagementSystem/university.db`.
- Windows uses `%LOCALAPPDATA%\UniversityManagementSystem\university.db`.

Back up the database file while the app is closed. Linked student, course, term, and payment records are kept for history. Records that have not been referenced can be permanently deleted or archived.

## Included workflows

- Administrator setup, login, password changes, and logout.
- Student and faculty records, departments, programs, courses, academic terms, and course offerings.
- Student program and course enrollment and faculty assignment to course offerings.
- Tuition charges, partial payments, payment history, and voids with a reason.
- Monthly faculty salaries, partial salary payments, payment history, and voids with a reason.
- Present, late, absent, and excused attendance with per-student rates.
- Exams, marks, calculated course percentages, and letter grades.
- Search, record status filters, and department and term filters where relevant.

## Interface and font credits

The desktop interface uses locally embedded Plus Jakarta Sans, with tabular figures for amounts and counts. The SIL Open Font License is in `Assets/Fonts/PlusJakartaSans-OFL.txt`.
