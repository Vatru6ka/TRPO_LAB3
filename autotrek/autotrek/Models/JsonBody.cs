using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace autotrek.Models;

/// <summary>
/// Обёртка над JSON-телом запроса. Нужна, чтобы различать три состояния поля:
/// «не передано», «передан null» и «передано значение» (это важно для PATCH,
/// где null у operatorId/phone снимает значение, а пропуск поля оставляет его как есть),
/// а также чтобы отклонять запросы с запрещёнными полями.
/// Все ошибки копятся в <see cref="Errors"/> и отдаются одним ответом VALIDATION_ERROR.
/// </summary>
public sealed class JsonBody
{
    public static readonly Regex EmailRegex = new(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.Compiled);

    private readonly Dictionary<string, JsonElement> _props;
    public List<ErrorDetail> Errors { get; } = new();

    private JsonBody(Dictionary<string, JsonElement> props) => _props = props;

    /// <summary>Возвращает null, если тело отсутствует или не является JSON-объектом.</summary>
    public static JsonBody? From(JsonElement? body)
    {
        if (body is not { ValueKind: JsonValueKind.Object } obj) return null;
        var props = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in obj.EnumerateObject()) props[p.Name] = p.Value;
        return new JsonBody(props);
    }

    public bool Has(string name) => _props.ContainsKey(name);
    public int Count => _props.Count;

    /// <summary>Каждое поле, которого нет в списке разрешённых, попадает в ошибки.</summary>
    public void RejectUnknown(params string[] allowed)
    {
        var set = new HashSet<string>(allowed, StringComparer.OrdinalIgnoreCase);
        foreach (var key in _props.Keys.Where(k => !set.Contains(k)))
            Errors.Add(new ErrorDetail(key, "Поле не допускается в этом запросе"));
    }

    /// <summary>Требует, чтобы было передано хотя бы одно из полей (для PATCH).</summary>
    public void RequireAny(params string[] fields)
    {
        if (!fields.Any(Has))
            Errors.Add(new ErrorDetail("body", "Нужно передать хотя бы одно поле: " + string.Join(", ", fields)));
    }

    // ---------- Строки ----------

    /// <summary>
    /// Строка с обрезкой крайних пробелов и проверкой длины.
    /// present = поле было в теле; isNull = передан явный null (допустим только при allowNull).
    /// </summary>
    public string? String(string name, bool required, int minLen, int maxLen, string message,
        out bool present, out bool isNull, bool allowNull = false)
    {
        present = _props.TryGetValue(name, out var el);
        isNull = false;

        if (!present)
        {
            if (required) Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }

        if (el.ValueKind == JsonValueKind.Null)
        {
            if (allowNull) { isNull = true; return null; }
            Errors.Add(new ErrorDetail(name, required ? "Обязательное поле" : "Значение не может быть null"));
            return null;
        }

        if (el.ValueKind != JsonValueKind.String)
        {
            Errors.Add(new ErrorDetail(name, "Ожидается строка"));
            return null;
        }

        var value = el.GetString()!.Trim();
        if (value.Length < minLen || value.Length > maxLen)
        {
            Errors.Add(new ErrorDetail(name, message));
            return null;
        }
        return value;
    }

    public string? String(string name, bool required, int minLen, int maxLen, string message) =>
        String(name, required, minLen, maxLen, message, out _, out _);

    /// <summary>Email: до 320 символов, приводится к нижнему регистру.</summary>
    public string? Email(string name, bool required)
    {
        var v = String(name, required, 1, 320, "Некорректный формат email", out var present, out _);
        if (v is null) return null;
        v = v.ToLowerInvariant();
        if (!EmailRegex.IsMatch(v))
        {
            Errors.Add(new ErrorDetail(name, "Некорректный формат email"));
            return null;
        }
        return v;
    }

    /// <summary>Пароль: 8–128 символов, минимум одна буква и одна цифра. Пробелы не обрезаются.</summary>
    public string? Password(string name)
    {
        if (!_props.TryGetValue(name, out var el) || el.ValueKind != JsonValueKind.String)
        {
            Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }
        var p = el.GetString()!;
        if (p.Length < 8 || p.Length > 128 || !p.Any(char.IsLetter) || !p.Any(char.IsDigit))
        {
            Errors.Add(new ErrorDetail(name, "Пароль от 8 до 128 символов, минимум одна буква и одна цифра"));
            return null;
        }
        return p;
    }

    // ---------- Числа, UUID, даты, логические ----------

    public int? Int(string name, bool required, int min, int max, string message)
    {
        if (!_props.TryGetValue(name, out var el))
        {
            if (required) Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }
        if (el.ValueKind != JsonValueKind.Number || !el.TryGetInt32(out var v) || v < min || v > max)
        {
            Errors.Add(new ErrorDetail(name, message));
            return null;
        }
        return v;
    }

    public Guid? Uuid(string name, bool required, out bool present, out bool isNull, bool allowNull = false)
    {
        present = _props.TryGetValue(name, out var el);
        isNull = false;
        if (!present)
        {
            if (required) Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }
        if (el.ValueKind == JsonValueKind.Null)
        {
            if (allowNull) { isNull = true; return null; }
            Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }
        if (el.ValueKind != JsonValueKind.String || !Guid.TryParse(el.GetString(), out var g))
        {
            Errors.Add(new ErrorDetail(name, "Ожидается UUID"));
            return null;
        }
        return g;
    }

    public Guid? Uuid(string name, bool required) => Uuid(name, required, out _, out _);

    /// <summary>Дата в формате ГГГГ-ММ-ДД.</summary>
    public DateOnly? Date(string name, bool required)
    {
        if (!_props.TryGetValue(name, out var el))
        {
            if (required) Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }
        if (el.ValueKind != JsonValueKind.String ||
            !DateOnly.TryParseExact(el.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
        {
            Errors.Add(new ErrorDetail(name, "Дата в формате ГГГГ-ММ-ДД"));
            return null;
        }
        return d;
    }

    public bool? Bool(string name, bool required)
    {
        if (!_props.TryGetValue(name, out var el))
        {
            if (required) Errors.Add(new ErrorDetail(name, "Обязательное поле"));
            return null;
        }
        if (el.ValueKind is JsonValueKind.True) return true;
        if (el.ValueKind is JsonValueKind.False) return false;
        Errors.Add(new ErrorDetail(name, "Ожидается true или false"));
        return null;
    }
}
