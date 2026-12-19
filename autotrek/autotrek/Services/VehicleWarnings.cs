namespace autotrek.Services;

/// <summary>
/// Расчёт предупреждений по ТС (раздел «Описание задачи, обосновывающей коммерческий интерес»).
/// fuelWarning = fuel_level_percent &lt;= critical_fuel_percent.
/// serviceStatus: OK, если пробег &lt; next − 500; SOON, если next − 500 &lt;= пробег &lt; next; OVERDUE, если пробег &gt;= next.
/// </summary>
public static class VehicleWarnings
{
    public const int SoonThresholdKm = 500;

    public static bool FuelWarning(int fuelLevelPercent, int criticalFuelPercent) =>
        fuelLevelPercent <= criticalFuelPercent;

    public static string ServiceStatus(int mileageKm, int nextServiceMileageKm) =>
        mileageKm >= nextServiceMileageKm ? "OVERDUE" :
        mileageKm >= nextServiceMileageKm - SoonThresholdKm ? "SOON" : "OK";
}
