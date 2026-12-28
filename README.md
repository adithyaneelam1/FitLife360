# FitLife360

FitLife360 is a health and fitness web application built with ASP.NET MVC 5. It combines a multilingual food encyclopedia, fitness and yoga directories, private personal tracking, a meal planner and an optional AI assistant that runs on your own computer.

The project follows one main rule: **nutrition information must be traceable.** Every nutrition profile names its source, a food becomes public only after its nutrition has been verified, and a missing value is shown as "Not available", never as zero.

> **Status:** in active development and not production-ready. See [Project status](#project-status-and-roadmap).
>
> **Health notice:** FitLife360 gives general information. It is not medical advice and does not replace a doctor or dietitian.

## Contents

- [Modules](#modules)
- [Technology](#technology)
- [Architecture](#architecture)
- [Getting started](#getting-started)
- [Database and migrations](#database-and-migrations)
- [Food data](#food-data)
- [AI configuration](#ai-configuration)
- [Tests](#tests)
- [Security and privacy](#security-and-privacy)
- [Project status and roadmap](#project-status-and-roadmap)
- [License](#license)

## Modules

### Food Encyclopedia
- Search, categories, food details and a side-by-side comparison of two foods.
- Food names in English, Telugu and Hindi, with transliterations.
- Admin tools for foods, images, categories, sources and health notes.
- A publishing checklist, an audit log, and a two-person rule: nobody can verify nutrition that they entered or edited.

### Fitness and Gym
- Public directories of gyms, trainers, exercises and workout plans.
- Members can register a gym, offer membership plans, request memberships and build workout plans.
- Admins review gyms and trainer profiles before they are public.

### Yoga and Wellness
- Yoga classes with booking and cancellation, and a list of instructors.
- Guided meditations, breathing exercises with a timer, and articles.
- Calculators for BMI, daily calories, protein and water, for adults.

### Personal Fitness Tracking
- Weight, BMI, food diary, water and workout log.
- Personal goals, with weekly and monthly reports.
- Records are visible only to their owner. Admins cannot see them.

### AI Assistant
- Answers general questions about fitness, food and wellness, for signed-in users.
- Uses a member's tracking records only when the member switches this on.
- Has fixed messages for emergencies and checks that block known kinds of unsafe advice.

### AI Food & Nutrition Assistant
- Answers questions about published foods with verified nutrition.
- C# code does the search, comparison and ranking. The model only explains the values of one food, and the explanation is checked before it is shown.

### AI Diet & Meal Planner
- Daily and weekly plans for breakfast, lunch, evening snack and dinner.
- Vegetarian, vegetarian with eggs, vegan and non-vegetarian diets, ten allergens, and foods to leave out.
- Replace single foods or whole meals, print a shopping list, and compare a plan with the food diary.
- C# code chooses the foods and calculates all amounts, so the planner works without AI. An optional button asks the model to pick foods from a list that already fits the member.

## Technology

| Area | Used |
|---|---|
| Web | ASP.NET MVC 5.3, Razor, ASP.NET Identity 2 |
| Platform | .NET Framework 4.8, C# |
| Data | Entity Framework 6.5 (Code First migrations), SQL Server |
| Front end | Bootstrap 5.3, JavaScript, jQuery 3.7, Chart.js |
| AI (optional) | [Ollama](https://ollama.com), running locally |
| Tests | MSTest |

## Architecture

The solution has six projects. Controllers stay thin, and the business rules are in the service layer.

| Project | Contains | References |
|---|---|---|
| `FitLife360.Common` | Shared constants, such as role names | - |
| `FitLife360.Core` | Entities, enums, interfaces, input and result models | Common |
| `FitLife360.Data` | `DbContext`, EF configurations, migrations, lookup data | Common, Core |
| `FitLife360.Services` | Business rules, calculations, AI, imports, image processing | Common, Core, Data |
| `FitLife360.Web` | Controllers, views, scripts, styles and the Admin area | All of the above |
| `FitLife360.Tests` | Unit, database and browser-level tests | All of the above |

```
FitLife360.sln
FitLife360.Common/ ... FitLife360.Tests/   the six projects
docs/
  food-data.md                             how to supply food data
  ai/                                      AI design, limits and languages
tools/
  FoodImport/                              food import from the command line
  TestSite/                                separate test site and test database
  food-sample-review/                      example food data file
```

Services receive the current user as an `Actor` and return an `OperationResult`, so permissions are checked in the services as well as in the controllers.

## Getting started

### Prerequisites

- Windows
- Visual Studio 2022 or later with the **ASP.NET and web development** workload
- .NET Framework 4.8 developer pack (targeting pack)
- SQL Server; the default settings expect a local SQL Server Express instance named `SQLEXPRESS`
- Optional: Ollama, for the AI features

### Set up

1. Clone the repository and open `FitLife360.sln` in Visual Studio.
2. Build the solution. Visual Studio restores the NuGet packages. From a Developer PowerShell you can run:

   ```powershell
   msbuild FitLife360.sln /t:Restore /p:RestorePackagesConfig=true
   msbuild FitLife360.sln
   ```

3. Check the connection string and create the database, as described in [Database and migrations](#database-and-migrations).
4. Set `FitLife360.Web` as the startup project and start it.
5. Create the first Admin: open `/setup`. This writes a one-time token, valid for 24 hours, to `FitLife360.Web/App_Data/admin-setup-token.txt`. Enter the token in the form and choose your own password. Afterwards `/setup` is closed and returns "not found".

There are no default accounts or passwords. People who register get the Member role. An Admin manages accounts and roles at `/admin/users`. Verifying nutrition needs an Admin who did not enter it, so give a second person the Admin role there.

A new database holds only lookup data: roles, languages, food categories, nutrients and two source names. It has no foods, exercises, classes or articles, so the public pages are empty until content is added and published.

## Database and migrations

The connection string is named `FitLife360Connection` and is in `FitLife360.Web/Web.config`:

```xml
<add name="FitLife360Connection"
     connectionString="Data Source=.\SQLEXPRESS;Initial Catalog=FitLife360;Integrated Security=True;..."
     providerName="System.Data.SqlClient" />
```

Change `Data Source` if your SQL Server has another name. Use Windows sign-in for development. Set production connection strings in the hosting environment, not in the repository.

The application never creates or changes the database by itself. Run the EF6 migrations in one of two ways.

**Package Manager Console in Visual Studio:**

```powershell
Update-Database -ProjectName FitLife360.Data -StartUpProjectName FitLife360.Web -ConnectionStringName FitLife360Connection
```

**PowerShell, from the repository folder, after a build:**

```powershell
$root = (Get-Location).Path
& "$root\packages\EntityFramework.6.5.1\tools\net45\any\ef6.exe" database update `
    --assembly "$root\FitLife360.Web\bin\FitLife360.Data.dll" `
    --migrations-config FitLife360.Data.Migrations.Configuration `
    --config "$root\FitLife360.Web\Web.config" `
    --connection-string-name FitLife360Connection
```

Both also add missing lookup data. They never overwrite existing rows. Back up a database that holds data before you migrate it.

## Food data

The repository contains **no food data**, because permission to redistribute the original source has not been confirmed. The application builds and runs without it, and Admins can add foods by hand.

To import your own data, start from `tools/food-sample-review/food-data.example.json` and follow [docs/food-data.md](docs/food-data.md). Only use data that you are allowed to use. Imported foods arrive as unverified drafts.

## AI configuration

**The AI is off by default,** and the production settings keep it off. Everything else works without it.

To try it on your computer:

1. Install Ollama and download the model the project was tested with:

   ```powershell
   ollama pull qwen3.5:4b
   ```

2. Recommended: set the environment variables `OLLAMA_HOST=127.0.0.1:11434` and `OLLAMA_NO_CLOUD=1`, then restart Ollama. It then listens only on this computer, and its cloud features are off.
3. Set `Ai.Enabled` to `true` in `FitLife360.Web/Web.config` and restart the site.

| Setting | Default | Meaning |
|---|---|---|
| `Ai.Enabled` | `false` | Switches the AI features on |
| `Ai.Ollama.BaseUrl` | `http://127.0.0.1:11434` | This computer, or an `https` address |
| `Ai.Ollama.Model` | `qwen3.5:4b` | The model; Ollama cloud models are refused |
| `Ai.MessagesPerHour`, `Ai.MessagesPerDay` | `20`, `60` | Limits for each person |
| `Ai.Languages` | `en` | Languages the assistant may answer in |

A wrong value switches the AI off and writes the reason to `App_Data/ai.log`. No API key is needed.

In our tests the model used between 4 and 5 GB of memory. Hindi and Telugu answers are off because their health advice was not reliable enough. See [docs/ai/ai-architecture.md](docs/ai/ai-architecture.md) and [docs/ai/language-support.md](docs/ai/language-support.md).

## Tests

Build the solution first. Run tests in Test Explorer, or from a Developer PowerShell.

**Unit tests** need no database:

```powershell
vstest.console.exe FitLife360.Tests\bin\Debug\FitLife360.Tests.dll /TestCaseFilter:"TestCategory!=Integration&TestCategory!=EndToEnd"
```

One test is skipped when the optional food data file is missing.

**Database tests** use a separate database, `FitLife360_Test`. This script creates and migrates it, and prepares a copy of the site for testing:

```powershell
powershell -ExecutionPolicy Bypass -File tools\TestSite\Start-TestSite.ps1
vstest.console.exe FitLife360.Tests\bin\Debug\FitLife360.Tests.dll /TestCaseFilter:"TestCategory=Integration"
```

The script and `FitLife360.Tests/App.config` also expect the `SQLEXPRESS` instance; the script has a `-Server` option. Almost all database tests run in a transaction that is undone. One import test saves invented foods and then deletes them.

**End-to-end tests** send requests to the running test site and create temporary accounts in `FitLife360_Test`. They are skipped unless you start the test site (`Start-TestSite.ps1 -Start`) and set `FITLIFE360_E2E_BASEURL` to `http://localhost:8361`. The assistant tests need extra AI settings on the test site.

Never point the tests at a database that holds real data.

## Security and privacy

- **Accounts:** passwords are hashed by ASP.NET Identity. Wrong passwords are limited for each account and for each internet address, for 15 minutes. A browser that signed in before has its own limit, so nobody can lock out another person. Sign-ups are limited too.
- **Errors:** unexpected errors are written to `App_Data/errors.log` without messages, addresses or personal data. Visitors see an error number.
- **HTTPS:** the Release configuration redirects to HTTPS and sends cookies only over HTTPS. Behind a reverse proxy, set `Site.ProxyAddresses` in `Web.config`.
- **Roles:** Admin, FoodEditor, Trainer and Member. Admin pages and services both check permissions.
- **Account changes:** the last active Admin can't be locked, deactivated or lose the role, and Admins can't do this to themselves. Giving Admin access needs the acting Admin's password. Every change is recorded in the account history. Open sessions end within a minute.
- **Forms:** all actions that change data are protected against forged requests.
- **Private records:** tracking records, diet choices and meal plans belong to one member. There is no exception for Admins.
- **Images:** uploads are checked by content and re-encoded before they are stored.
- **AI:** the model has no access to the database. Chats are kept in server memory and removed after 30 idle minutes. Logs never contain questions or answers.
- **AI limits:** the safety checks recognise known patterns. They cannot catch every wrong or unsafe answer.
- **Allergens:** allergen information does not cover traces, brands or packaged products. Always check the label.
- **Secrets:** never commit passwords, tokens or production connection strings. `.gitignore` already excludes the setup token, logs, local database files and publish profiles.

Please do not post security problems with private details in a public issue.

## Project status and roadmap

All modules listed above are built and have automated tests. FitLife360 has not been deployed or reviewed for production.

**Known limitations**

- The application sends no email. An Admin creates a one-time password link and gives it to the account's owner.
- Signed-in users can't change their own password yet without such a link.
- The import accepts exactly ten foods at a time.
- AI limits and chats are kept in memory, which suits a single web server.
- The health and safety rules were written by the developer and have not been reviewed by a health professional.

**Planned**

- More published, verified content
- AI modules for fitness coaching, progress analysis, and yoga and wellness
- Hindi and Telugu AI answers, after review by native speakers
- Final design, performance and deployment work for a public website

## License

No license has been chosen yet. Until one is added, all rights are reserved.
