---
name: add-migration
description: Use when the Bookify model changes and the database needs an EF Core migration, or when asked to update, review, or apply the schema.
argument-hint: <migration name or model change, e.g. "Add_Reviews" or "add a review table">
---

# Add an EF Core Migration

Migrations live in **Bookify.Infrastructure**; **Bookify.Api** is the startup project because it owns configuration and DI.

## Steps

1. **Finish the model change first.** Entity + value objects + `IEntityTypeConfiguration` + repository + DI registration. The migration reads the compiled model, so the solution must build. No `DbSet` is needed — `ApplicationDbContext` discovers configurations from the assembly.
2. **Create the migration** from the repository root:

   ```bash
   dotnet ef migrations add {Migration_Name} \
     --project src/Bookify.Infrastructure \
     --startup-project src/Bookify.Api
   ```

   Names are `PascalCase_With_Underscores`: `Add_Reviews`, `Add_User_IdentityId`, `Add_Outbox_Messages`.

3. **Review the generated files** in `src/Bookify.Infrastructure/Migrations/`:
   - `Up`/`Down` do what you expect.
   - Table and column names are snake_case (the naming convention does this).
   - Owned types (`Address`, `Money`, `DateRange`) produce the expected columns.
   - Conversions (`HasConversion`) produce the expected column types.
   - Nothing unexpected is dropped or renamed.
4. **Apply it.** In Development the API runs `ApplyMigrations()` on startup, so:

   ```bash
   docker compose up -d
   dotnet run --project src/Bookify.Api
   ```

   To apply explicitly:

   ```bash
   dotnet ef database update \
     --project src/Bookify.Infrastructure \
     --startup-project src/Bookify.Api
   ```

## Rules

- Needs the EF tool: `dotnet tool install --global dotnet-ef` if `dotnet ef` is missing. Keep the tool's major version aligned with the EF Core packages.
- Never edit a migration that has been applied or committed — add a new one.
- To drop the last **unapplied** migration:
  `dotnet ef migrations remove --project src/Bookify.Infrastructure --startup-project src/Bookify.Api`
- Keep the model change and its migration together. If the repo is under git, commit them in one change.
- If the target framework is upgraded, add the migration after the package bump and restore succeed; regenerate `ApplicationDbContextModelSnapshot` by adding a new migration rather than hand-editing it.
- Run `dotnet build Bookify.sln` and the relevant tests after applying.
