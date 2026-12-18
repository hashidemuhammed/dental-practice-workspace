export type FoundationSummary = {
  status: "ready";
  mode: string;
  schemaVersion: number;
  sampleClinicCount: number;
};

export type SessionPrincipal = {
  id: string;
  username: string;
  displayName: string;
  isActive: boolean;
};

export type ActiveMembership = {
  membershipId: string;
  clinicId: number;
  clinicCode: string;
  clinicName: string;
  capability: "ClinicAdmin" | "Receptionist" | "Dentist" | "PlatformReviewer";
  validFromUtc: string;
  validUntilUtc: string | null;
};

export type ActivePatientGrant = {
  grantId: string;
  clinicId: number;
  clinicCode: string;
  clinicName: string;
  status: string;
  grantedAtUtc: string;
};

export type PatientSession = {
  patientIdentityId: string;
  normalizedLogin: string;
  fullName: string;
  clinicGrants: ActivePatientGrant[];
};

export type SessionPayload = {
  principal: SessionPrincipal;
  memberships: ActiveMembership[];
  patientIdentity: PatientSession | null;
};

export type DentistProfile = {
  id: string;
  clinicId: number;
  principalId: string;
  licenseNumber: string;
  specialty: string;
  workingHoursJson: string;
  isActive: boolean;
};

export type StaffMember = {
  membershipId: string;
  principalId: string;
  username: string;
  displayName: string;
  capability: "ClinicAdmin" | "Receptionist" | "Dentist" | "PlatformReviewer";
  isActive: boolean;
  validFromUtc: string;
  validUntilUtc: string | null;
  revokedAtUtc: string | null;
  dentistProfile: DentistProfile | null;
};

export type ClinicSettingsResponse = {
  clinicId: number;
  version: number;
  name: string;
  town: string;
  timezone: string;
  settingsJson: string;
  createdAtUtc: string;
  dentistProfiles: DentistProfile[];
};

export type AuditEventItem = {
  id: number;
  clinicId: number | null;
  actorPrincipalId: string | null;
  action: string;
  resourceType: string;
  resourceId: string;
  outcome: string;
  reason: string;
  correlationId: string;
  occurredAtUtc: string;
};

export type AuditPage = {
  items: AuditEventItem[];
  nextCursor: number | null;
  hasMore: boolean;
};

export type RegisterPatientResponse = {
  principalId: string;
  patientIdentityId: string;
  login: string;
  fullName: string;
  accountType: string;
};

export type PublicDentistProjection = {
  dentistId: string;
  displayName: string;
  specialty: string;
};

export type PublicClinicProjection = {
  id: number;
  code: string;
  name: string;
  town: string;
  timezone: string;
  latitude: number;
  longitude: number;
  dentists: PublicDentistProjection[];
};

export type AvailableSlot = {
  dentistId: string;
  dentistName: string;
  specialty: string;
  startUtc: string;
  endUtc: string;
  localStart: string;
  localEnd: string;
  displayTime: string;
};

export type AvailableSlotsResponse = {
  clinicId: number;
  clinicCode: string;
  clinicName: string;
  localTimezone: string;
  date: string;
  slots: AvailableSlot[];
};

export type AppointmentEventItem = {
  id: number;
  eventType: string;
  fromStatus: string | null;
  toStatus: string;
  priorStartUtc: string | null;
  priorEndUtc: string | null;
  priorVersion: number | null;
  newStartUtc: string | null;
  newEndUtc: string | null;
  newVersion: number | null;
  reasonCode: string | null;
  occurredAtUtc: string;
};

export type AppointmentItem = {
  id: string;
  clinicId: number;
  clinicCode: string;
  clinicName: string;
  localTimezone: string;
  dentistId: string;
  dentistName: string;
  patientIdentityId: string;
  patientName: string;
  startUtc: string;
  endUtc: string;
  localStart: string;
  localEnd: string;
  status: "Booked" | "CheckedIn" | "Completed" | "Cancelled" | "NoShow";
  version: number;
  reasonCode: string | null;
  rescheduledFromAppointmentId: string | null;
  rescheduledFromStartUtc: string | null;
  rescheduledFromEndUtc: string | null;
  rescheduledFromVersion: number | null;
  createdAtUtc: string;
  updatedAtUtc: string;
  history: AppointmentEventItem[];
};

export type ReceptionQueueItem = {
  appointmentId: string;
  dentistId: string;
  dentistName: string;
  patientIdentityId: string;
  patientName: string;
  startUtc: string;
  endUtc: string;
  localStart: string;
  localEnd: string;
  status: "Booked" | "CheckedIn" | "Completed" | "Cancelled" | "NoShow";
  version: number;
  reasonCode: string | null;
  rescheduledFromStartUtc: string | null;
  rescheduledFromEndUtc: string | null;
  rescheduledFromVersion: number | null;
  history: AppointmentEventItem[];
};

export type ReceptionQueueResponse = {
  clinicId: number;
  clinicCode: string;
  clinicName: string;
  localTimezone: string;
  date: string;
  items: ReceptionQueueItem[];
};

export type ClinicPatientSummary = {
  patientIdentityId: string;
  fullName: string;
  normalizedLogin: string;
  grantStatus: string;
};
