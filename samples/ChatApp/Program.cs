using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SignalrSpec.Proxy;
using SignalrSpec.Samples.ChatApp;
using SignalrSpec.Samples.ChatApp.Hubs;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSignalR();
builder.Services.AddSignalrSpecValidation(
    SignalrSpecContract.Schema,
    ValidationMode.Log);

var app = builder.Build();

app.MapHub<ChatHub>("/hubs/chat");

app.Run();
