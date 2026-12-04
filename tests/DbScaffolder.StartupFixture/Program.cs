using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
{
    ["ConnectionStrings:Fixture"] = "Server=host;Database=Fixture",
    ["DirectFixture"] = "Server=direct;Database=Direct",
    ["ConnectionStrings:DirectFixture"] = "Server=fallback;Database=Fallback"
});

var app = builder.Build();
app.MapGet("/", () => "startup fixture");
app.Run();
