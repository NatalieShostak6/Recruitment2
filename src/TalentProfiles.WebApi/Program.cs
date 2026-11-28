// Каркас Presentation-шару. Реєстрація шарів (AddApplication/AddInfrastructure) з'являється разом із ними.
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllers();

var app = builder.Build();
app.MapControllers();
app.Run();

/// <summary>Потрібен для WebApplicationFactory в API-тестах.</summary>
public partial class Program;
