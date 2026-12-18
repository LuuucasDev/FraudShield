using FraudShield.Api.Endpoints;
using FraudShield.Application;
using FraudShield.Infrastructure;
using FraudShield.Infrastructure.Persistence;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddFraudShieldApplication();
builder.Services.AddFraudShieldInfrastructure(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddOpenApi();

var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    // Demo-friendly schema creation; a production deployment would run EF migrations in the pipeline.
    await scope.ServiceProvider.GetRequiredService<FraudShieldDbContext>().Database.EnsureCreatedAsync();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapOpenApi();
app.MapScalarApiReference(o => o.WithTitle("FraudShield API"));
app.MapHealthChecks("/health");
app.MapGet("/", () => Results.Redirect("/scalar")).ExcludeFromDescription();

app.MapTransactionEndpoints();
app.MapReviewEndpoints();

app.Run();

public partial class Program;
