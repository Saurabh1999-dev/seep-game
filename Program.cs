using Microsoft.EntityFrameworkCore;
using SeepGame.Contracts.Interfaces;
using SeepGame.Data;
using SeepGame.Repositories;
using SeepGame.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// EF Core
builder.Services.AddDbContext<SeepDbContext>(opt =>
    opt.UseSqlServer(builder.Configuration.GetConnectionString("SeepDb")));

// CORS (define BEFORE Build)
var corsPolicy = "All";
builder.Services.AddCors(opt =>
{
    opt.AddPolicy(corsPolicy, p =>
        p.WithOrigins("http://localhost:3000", "https://localhost:3000")
         .AllowAnyHeader()
         .AllowAnyMethod()
         .AllowCredentials()); // only if using cookies/auth
});
// DI for repos/services
builder.Services.AddScoped<IGameRepository, GameRepository>();

builder.Services.AddSingleton<IHandSnapshotStore, InMemoryHandSnapshotStore>();
builder.Services.AddScoped<IHandService, HandService>();
builder.Services.AddScoped<IGameService, GameService>();

// NEW: bid snapshot store + bid service
builder.Services.AddSingleton<IBidSnapshotStore, InMemoryBidSnapshotStore>();
builder.Services.AddScoped<IBidService, BidService>();
builder.Services.AddSingleton<IBotService, BotService>();

var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors(corsPolicy);
app.UseHttpsRedirection();
app.MapControllers();

app.Run();
