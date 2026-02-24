namespace FlichClone.Models;

/// <summary>
/// Represents a ride booking request from a user.
/// </summary>
public sealed record RideRequest(
    string Pickup,
    string Dropoff,
    string RiderName,
    DateTimeOffset Timestamp
);

/// <summary>
/// Represents a driver available for matching.
/// </summary>
public sealed record Driver(
    string DriverId,
    string Name,
    string Location,
    bool Available
);

/// <summary>
/// Represents a calculated fare estimate for a ride.
/// </summary>
public sealed record FareEstimate(
    decimal BaseFare,
    decimal SurgeFactor,
    decimal TotalFare,
    string Currency
);

/// <summary>
/// Possible statuses for a ride.
/// </summary>
public enum RideState
{
    Requested,
    DriverAssigned,
    EnRoute,
    Arrived,
    InProgress,
    Completed,
    Cancelled
}

/// <summary>
/// Represents the current status of an active ride.
/// </summary>
public sealed record RideStatus(
    string RideId,
    RideState Status,
    Driver? DriverInfo,
    string? EstimatedArrival
);

/// <summary>
/// Generic text response from an agent.
/// </summary>
public sealed record TextResponse(string Text);

/// <summary>
/// Routing decision made by the Supervisor agent.
/// </summary>
public sealed record RoutingDecision(
    string Intent,
    string Summary
);

/// <summary>
/// Combined result of a ride booking orchestration.
/// </summary>
public sealed record RideBookingResult(
    RideRequest Request,
    FareEstimate Fare,
    Driver AssignedDriver,
    string RideId
);

/// <summary>
/// Input passed to the SlackOrchestration from the HTTP trigger.
/// </summary>
public sealed record SlackInput(
    string UserMessage,
    string UserName,
    string ChannelId
);

/// <summary>
/// Payload for the PostThreadStarter activity — posts the visible "asked" message
/// to the channel and returns the Slack message ts used as thread_ts for replies.
/// </summary>
public sealed record SlackThreadStarterPayload(
    string ChannelId,
    string UserName,
    string CommandText
);

/// <summary>
/// Payload for the PostSlackReply activity — the channel and thread to reply into.
/// </summary>
public sealed record SlackReplyPayload(
    string ChannelId,
    string ThreadTs,
    string Text
);

/// <summary>
/// Approval decision sent back to the orchestration when the user clicks a Slack button.
/// Carried as the payload of the "RideApproval" external event.
/// </summary>
public sealed record ApprovalDecision(bool Approved, string UserId);

/// <summary>
/// Payload for the PostApprovalBlock activity — posts a Block Kit message with
/// Confirm / Cancel buttons into the Slack thread so the user can confirm the booking.
/// </summary>
public sealed record SlackApprovalPayload(
    string ChannelId,
    string ThreadTs,
    string InstanceId,
    RideBookingResult Booking
);
