


using Microsoft.AspNetCore.Mvc;
using ServiceA.Enrolment.Models;
using ServiceA.Enrolment.WebSockets;
using Capacity.Contracts;
using Grpc.Core;

namespace ServiceA.Enrolment.Controllers;

[ApiController]
[Route("api/[controller]")]
public class EnrolmentsController : ControllerBase
{
    private static readonly List<EnrolmentModel> enrolments = new();

    private readonly CapacityService.CapacityServiceClient _capacityClient;
    private readonly WebSocketNotificationService _notificationService;

    public EnrolmentsController(
        CapacityService.CapacityServiceClient capacityClient,
        WebSocketNotificationService notificationService)
    {
        _capacityClient = capacityClient;
        _notificationService = notificationService;
    }

    [HttpGet]
    public IActionResult GetAll() => Ok(enrolments);

    [HttpGet("{id}")]
    public IActionResult GetById(int id)
    {
        var enrolment = enrolments.FirstOrDefault(e => e.Id == id);

        if (enrolment == null)
            return NotFound("Enrolment not found.");

        return Ok(enrolment);
    }

    [HttpPost]
    public async Task<IActionResult> Create(EnrolmentModel enrolment)
    {
        if (enrolment.Seats < 1 || enrolment.Seats > 5)
            return BadRequest("Seats must be between 1 and 5.");

        bool alreadyEnrolled = enrolments.Any(e =>
            e.TeamId == enrolment.TeamId &&
            e.CourseId == enrolment.CourseId &&
            e.IsActive);

        if (alreadyEnrolled)
            return Conflict("This team already has an active enrolment in this course.");

        int newId = enrolments.Count == 0
            ? 1
            : enrolments.Max(e => e.Id) + 1;

        try
        {
            var reply = await _capacityClient.ReserveAsync(
                new ReserveRequest
                {
                    ReservationId = newId.ToString(),
                    ResourceId = enrolment.ResourceId,
                    Seats = enrolment.Seats
                });

            enrolment.Id = newId;
            enrolment.IsActive = true;
            enrolments.Add(enrolment);

            await _notificationService.PublishAsync(
                enrolment.ResourceId,
                "Created",
                reply.Available
            );

            return CreatedAtAction(
                nameof(GetById),
                new { id = enrolment.Id },
                new
                {
                    Enrolment = enrolment,
                    Availability = reply
                });
        }
        catch (RpcException ex)
        {
            return StatusCode(502, new
            {
                Message = "Reservation failed in Service B.",
                Error = ex.Status.Detail
            });
        }
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> Update(
        int id,
        EnrolmentModel updatedEnrolment)
    {
        var existing = enrolments.FirstOrDefault(e => e.Id == id);

        if (existing == null)
            return NotFound("Enrolment not found.");

        if (!existing.IsActive)
            return BadRequest("Enrolment is not active.");

        if (updatedEnrolment.Seats < 1 ||
            updatedEnrolment.Seats > 5)
            return BadRequest("Seats must be between 1 and 5.");

        if (updatedEnrolment.ResourceId != existing.ResourceId)
            return BadRequest("Changing ResourceId is not supported.");

        bool alreadyEnrolled = enrolments.Any(e =>
            e.Id != id &&
            e.TeamId == updatedEnrolment.TeamId &&
            e.CourseId == updatedEnrolment.CourseId &&
            e.IsActive);

        if (alreadyEnrolled)
            return Conflict("This team already has an active enrolment in this course.");

        try
        {
            var reply = await _capacityClient.AdjustAsync(
                new AdjustRequest
                {
                    ReservationId = id.ToString(),
                    NewSeats = updatedEnrolment.Seats
                });

            existing.TeamId = updatedEnrolment.TeamId;
            existing.CourseId = updatedEnrolment.CourseId;
            existing.Seats = updatedEnrolment.Seats;

            await _notificationService.PublishAsync(
                existing.ResourceId,
                "Updated",
                reply.Available
            );

            return Ok(new
            {
                Enrolment = existing,
                Availability = reply
            });
        }
        catch (RpcException ex)
        {
            return StatusCode(502, new
            {
                Message = "Adjustment failed in Service B.",
                Error = ex.Status.Detail
            });
        }
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var enrolment = enrolments.FirstOrDefault(e => e.Id == id);

        if (enrolment == null)
            return NotFound("Enrolment not found.");

        if (!enrolment.IsActive)
            return Conflict("Enrolment already released.");

        try
        {
            var reply = await _capacityClient.ReleaseAsync(
                new ReleaseRequest
                {
                    ReservationId = id.ToString()
                });

            enrolment.IsActive = false;

            await _notificationService.PublishAsync(
                enrolment.ResourceId,
                "Cancelled",
                reply.Available
            );

            return Ok(new
            {
                Message = "Enrolment released successfully.",
                Availability = reply
            });
        }
        catch (RpcException ex)
        {
            return StatusCode(502, new
            {
                Message = "Release failed in Service B.",
                Error = ex.Status.Detail
            });
        }
    }
}
