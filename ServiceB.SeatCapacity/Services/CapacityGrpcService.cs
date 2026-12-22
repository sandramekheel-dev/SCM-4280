

using Capacity.Contracts;
using Grpc.Core;

namespace ServiceB.SeatCapacity.Services;

public class CapacityGrpcService : CapacityService.CapacityServiceBase
{
    private static readonly object Lock = new();

    private static readonly Dictionary<string, int> Total =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Lab01"] = 20,
            ["R1"] = 20,
            ["R2"] = 10,
            ["R3"] = 5
        };

    private static readonly Dictionary<string, Hold> Holds = new();

    private sealed class Hold
    {
        public string ResourceId = "";
        public int Seats;
        public bool Released;
    }

    private static string Normalize(string value) =>
        value?.Trim() ?? "";

    private static int Reserved(string resourceId) =>
        Holds.Values
            .Where(h => h.ResourceId.Equals(
                resourceId, StringComparison.OrdinalIgnoreCase)
                && !h.Released)
            .Sum(h => h.Seats);

    private static CapacityReply Snapshot(string resourceId)
    {
        var total = Total[resourceId];
        var reserved = Reserved(resourceId);

        return new CapacityReply
        {
            ResourceId = resourceId,
            Total = total,
            Reserved = reserved,
            Available = total - reserved
        };
    }

    private static void ValidateSeats(int seats)
    {
        if (seats < 1 || seats > 5)
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                "Seats must be between 1 and 5."
            ));
    }

    private static void Require(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new RpcException(new Status(
                StatusCode.InvalidArgument,
                $"{name} is required."
            ));
    }

    public override Task<CapacityReply> GetAvailability(
        AvailabilityRequest request,
        ServerCallContext context)
    {
        Require(request.ResourceId, "resource_id");

        var resourceId = Normalize(request.ResourceId);

        lock (Lock)
        {
            if (!Total.ContainsKey(resourceId))
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Resource not found."
                ));

            return Task.FromResult(Snapshot(resourceId));
        }
    }

    public override Task<CapacityReply> Reserve(
        ReserveRequest request,
        ServerCallContext context)
    {
        Require(request.ReservationId, "reservation_id");
        Require(request.ResourceId, "resource_id");
        ValidateSeats(request.Seats);

        var resourceId = Normalize(request.ResourceId);
        var reservationId = Normalize(request.ReservationId);

        lock (Lock)
        {
            if (!Total.ContainsKey(resourceId))
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Resource not found."
                ));

            if (Holds.ContainsKey(reservationId))
                throw new RpcException(new Status(
                    StatusCode.AlreadyExists,
                    "Reservation already exists."
                ));

            var available =
                Total[resourceId] - Reserved(resourceId);

            if (request.Seats > available)
                throw new RpcException(new Status(
                    StatusCode.ResourceExhausted,
                    "Insufficient capacity."
                ));

            Holds[reservationId] = new Hold
            {
                ResourceId = resourceId,
                Seats = request.Seats
            };

            return Task.FromResult(Snapshot(resourceId));
        }
    }

    public override Task<CapacityReply> Adjust(
        AdjustRequest request,
        ServerCallContext context)
    {
        Require(request.ReservationId, "reservation_id");
        ValidateSeats(request.NewSeats);

        var reservationId = Normalize(request.ReservationId);

        lock (Lock)
        {
            if (!Holds.TryGetValue(reservationId, out var hold))
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Reservation not found."
                ));

            if (hold.Released)
                throw new RpcException(new Status(
                    StatusCode.FailedPrecondition,
                    "Reservation already released."
                ));

            var delta = request.NewSeats - hold.Seats;

            var available =
                Total[hold.ResourceId] - Reserved(hold.ResourceId);

            if (delta > available)
                throw new RpcException(new Status(
                    StatusCode.ResourceExhausted,
                    "Insufficient capacity."
                ));

            hold.Seats = request.NewSeats;

            return Task.FromResult(Snapshot(hold.ResourceId));
        }
    }

    public override Task<CapacityReply> Release(
        ReleaseRequest request,
        ServerCallContext context)
    {
        Require(request.ReservationId, "reservation_id");

        var reservationId = Normalize(request.ReservationId);

        lock (Lock)
        {
            if (!Holds.TryGetValue(reservationId, out var hold))
                throw new RpcException(new Status(
                    StatusCode.NotFound,
                    "Reservation not found."
                ));

            if (hold.Released)
                throw new RpcException(new Status(
                    StatusCode.FailedPrecondition,
                    "Reservation already released."
                ));

            hold.Released = true;

            return Task.FromResult(Snapshot(hold.ResourceId));
        }
    }
}
