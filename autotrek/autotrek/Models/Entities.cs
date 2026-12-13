using System.ComponentModel.DataAnnotations.Schema;

namespace autotrek.Models;

[Table("accounts")]
public class Account
{
    [Column("id")] public Guid Id { get; set; }
    [Column("email")] public string Email { get; set; } = string.Empty;
    [Column("password_hash")] public string PasswordHash { get; set; } = string.Empty;
    [Column("full_name")] public string FullName { get; set; } = string.Empty;
    [Column("phone")] public string? Phone { get; set; }
    [Column("role")] public string Role { get; set; } = "USER";
    [Column("email_confirmed")] public bool EmailConfirmed { get; set; }
    [Column("is_logged_in")] public bool IsLoggedIn { get; set; }
    [Column("is_blocked")] public bool IsBlocked { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}

[Table("vehicles")]
public class Vehicle
{
    [Column("id")] public Guid Id { get; set; }
    [Column("plate_number")] public string PlateNumber { get; set; } = string.Empty;
    [Column("brand")] public string Brand { get; set; } = string.Empty;
    [Column("model")] public string Model { get; set; } = string.Empty;
    [Column("owner_id")] public Guid OwnerId { get; set; }
    [Column("operator_id")] public Guid? OperatorId { get; set; }
    [Column("fuel_level_percent")] public short FuelLevelPercent { get; set; }
    [Column("mileage_km")] public int MileageKm { get; set; }
    [Column("critical_fuel_percent")] public short CriticalFuelPercent { get; set; }
    [Column("next_service_mileage_km")] public int NextServiceMileageKm { get; set; }
    [Column("last_telemetry_at")] public DateTime? LastTelemetryAt { get; set; }
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}

[Table("maintenance_records")]
public class MaintenanceRecord
{
    [Column("id")] public Guid Id { get; set; }
    [Column("vehicle_id")] public Guid VehicleId { get; set; }
    [Column("service_date")] public DateOnly ServiceDate { get; set; }
    [Column("mileage_km")] public int MileageKm { get; set; }
    [Column("description")] public string Description { get; set; } = string.Empty;
    [Column("created_at")] public DateTime CreatedAt { get; set; }
    [Column("updated_at")] public DateTime UpdatedAt { get; set; }
}