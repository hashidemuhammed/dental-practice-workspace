namespace DentalPractice.Domain;

public sealed class Clinic
{
    public int Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Town { get; set; } = string.Empty;
    public string Timezone { get; set; } = "UTC";
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public bool IsActive { get; set; } = true;
}
