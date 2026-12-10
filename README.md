# Khabarwa — खबरवा

अपनी मिट्टी, अपनी खबर।

.NET 10 controller-based REST API, Blazor WebAssembly, Tailwind CSS and PostgreSQL via EF Core. No CQRS or MediatR.

## Architecture
- Domain: entities and enums.
- Application: contracts and service interfaces.
- Infrastructure: EF Core and service implementations.
- Api: REST controllers and composition root.
- UI: standalone Blazor WebAssembly.
- Tests: xUnit.

## Local development
Requires .NET 10 SDK, Node.js 24 and PostgreSQL.

```sh
cd src/Khabarwa.UI
npm install
npm run build:css
cd ../..
dotnet dev-certs https --trust
dotnet build Khabarwa.slnx
dotnet test Khabarwa.slnx
```

Configure `ConnectionStrings__DefaultConnection` using environment variables or local user secrets before starting the API. No credentials belong in Git. Run each project in a separate terminal with `dotnet run --project src/Khabarwa.Api` and `dotnet run --project src/Khabarwa.UI`. Development API/UI ports: 7100/7101 (HTTPS). For production configure allowed CORS origins and UI ApiBaseUrl or use a same-origin reverse proxy.

This is an initial scaffold; authentication, schema migrations, editorial CMS, ingestion, public news rendering and social publishing are not implemented yet.
