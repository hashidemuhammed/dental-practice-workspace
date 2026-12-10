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
