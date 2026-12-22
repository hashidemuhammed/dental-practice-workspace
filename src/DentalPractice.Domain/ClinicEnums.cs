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

public enum AllergyStatus
{
    Unknown = 0,
    NoKnownAllergies = 1,
    Present = 2
}

public enum AllergyStatusSource
{
    None = 0,
    PatientReported = 1,
    ClinicianRecorded = 2
}

public enum AllergyStatusVerificationState
{
    NotAssessed = 0,
    Unverified = 1,
    Verified = 2,
    Disputed = 3
}

public enum CareGrantStatus
{
    Active = 1,
    Revoked = 2
}

public enum HistoryEntryType
{
    MedicalHistory = 1,
    MedicationHistory = 2,
    DentalHistory = 3,
    AllergyAssertion = 4,
    GeneralNote = 5
}

public enum ClinicalProvenanceSource
{
    PatientReported = 1,
    ClinicianRecorded = 2,
    ExternalUnverified = 3
}

public enum ClinicalVerificationState
{
    Unverified = 1,
    Verified = 2,
    Disputed = 3
}

public enum AllergyAssertionType
{
    Allergy = 1,
    NoKnownAllergies = 2
}

public enum EncounterWorkflowStatus
{
    Draft = 1,
    InReview = 2,
    Approved = 3,
    Rejected = 4
}
