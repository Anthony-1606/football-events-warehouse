var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

// Placeholder liveness endpoint; Phase 4 replaces it with real health checks (including the database).
app.MapGet("/health", () => Results.Ok("Healthy"));

await app.RunAsync();
