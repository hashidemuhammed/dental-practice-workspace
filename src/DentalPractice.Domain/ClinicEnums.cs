namespace DentalPractice.Domain;

public enum ClinicCapability
{
    ClinicAdmin = 1,
    Receptionist = 2,
    Dentist = 3,
    PlatformReviewer = 4
}

public enum ClinicPatientGrantStatus
{
    Active = 1,
    Revoked = 2
}

public enum AppointmentStatus
{
    Booked = 1,
    CheckedIn = 2,
    Completed = 3,
    Cancelled = 4,
    NoShow = 5
}
