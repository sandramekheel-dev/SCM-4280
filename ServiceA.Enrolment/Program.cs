
using Grpc.Net.Client;
using Capacity.Contracts;

AppContext.SetSwitch(
    "System.Net.Http.SocketsHttpHandler.Http2UnencryptedSupport",
    true
);

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();

builder.Services.AddSingleton(
    GrpcChannel.ForAddress("http://localhost:5200")
);

builder.Services.AddSingleton(sp =>
    new CapacityService.CapacityServiceClient(
        sp.GetRequiredService<GrpcChannel>()
    )
);

var app = builder.Build();

app.MapControllers();

app.Run();

