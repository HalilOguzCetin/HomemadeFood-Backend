namespace HomemadeFood.Api.Entities;

public enum CourierApprovalStatus { Pending = 0, Approved = 1, Rejected = 2, Suspended = 3 }
public enum DeliveryStatus
{
    AwaitingAssignment = 0, Offered = 1, Assigned = 2, AtPickup = 3,
    PickedUp = 4, AtDropoff = 5, Delivered = 6, Failed = 7, Cancelled = 8,
    Returning = 9, Returned = 10
}
// Values 0 and 1 are referenced by the generated active-assignment indexes.
public enum DeliveryAssignmentStatus
{
    Offered = 0, Accepted = 1, Declined = 2, Expired = 3,
    Cancelled = 4, Completed = 5, Failed = 6
}
