using Microsoft.AspNetCore.Server.Kestrel.Core;
using ServiceB.SeatCapacity.Services;
var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(o =>
    o.ListenLocalhost(5200, l => l.Protocols = HttpProtocols.Http2));
builder.Services.AddGrpc();
var app = builder.Build();
app.MapGrpcService<CapacityGrpcService>();
app.Run();
