// Copyright (c) DGP Studio. All rights reserved.
// Licensed under the MIT license.

using System.Globalization;
using System.IO;
using Windows.Storage;

namespace Snap.Hutao.Core.Setting;

internal static class PortableLocalSettings
{
    private const string SettingsFileName = "LocalSettings.json";

    private static readonly Lock SyncRoot = new();
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
    };

    private static SettingsRoot? cachedRoot;

    public static bool TryGetValue<T>(string key, out T value)
    {
        lock (SyncRoot)
        {
            SettingsRoot root = EnsureLoaded();
            if (root.Values.TryGetValue(key, out TypedEntry? entry) && TryDeserialize(entry, out object? raw))
            {
                if (raw is null)
                {
                    value = default!;
                    return true;
                }

                if (raw is T typed)
                {
                    value = CloneIfComposite(typed);
                    return true;
                }
            }

            value = default!;
            return false;
        }
    }

    public static void SetValue<T>(string key, T value)
    {
        lock (SyncRoot)
        {
            SettingsRoot root = EnsureLoaded();
            if (value is null)
            {
                root.Values.Remove(key);
            }
            else
            {
                root.Values[key] = Serialize(value);
            }

            SaveLocked(root);
        }
    }

    public static int GetContainerInt32(string containerName, string subContainerName, string key, int defaultValue = 0)
    {
        lock (SyncRoot)
        {
            SettingsRoot root = EnsureLoaded();
            string containerKey = $"{containerName}/{subContainerName}";
            if (root.Containers.TryGetValue(containerKey, out Dictionary<string, TypedEntry>? container)
                && container.TryGetValue(key, out TypedEntry? entry)
                && TryDeserialize(entry, out object? raw)
                && raw is int intValue)
            {
                return intValue;
            }

            return defaultValue;
        }
    }

    public static void SetContainerInt32(string containerName, string subContainerName, string key, int value)
    {
        lock (SyncRoot)
        {
            SettingsRoot root = EnsureLoaded();
            string containerKey = $"{containerName}/{subContainerName}";
            if (!root.Containers.TryGetValue(containerKey, out Dictionary<string, TypedEntry>? container))
            {
                container = [];
                root.Containers[containerKey] = container;
            }

            container[key] = Serialize(value);
            SaveLocked(root);
        }
    }

    public static T CloneIfComposite<T>(T value)
    {
        if (value is ApplicationDataCompositeValue composite)
        {
            return (T)(object)CloneComposite(composite);
        }

        return value;
    }

    private static ApplicationDataCompositeValue CloneComposite(ApplicationDataCompositeValue source)
    {
        ApplicationDataCompositeValue clone = [];
        foreach (KeyValuePair<string, object> pair in source)
        {
            clone[pair.Key] = pair.Value;
        }

        return clone;
    }

    private static string GetSettingsFilePath()
    {
        return Path.Combine(AppContext.BaseDirectory, SettingsFileName);
    }

    private static SettingsRoot EnsureLoaded()
    {
        if (cachedRoot is not null)
        {
            return cachedRoot;
        }

        string filePath = GetSettingsFilePath();
        if (File.Exists(filePath))
        {
            try
            {
                string json = File.ReadAllText(filePath);
                cachedRoot = JsonSerializer.Deserialize<SettingsRoot>(json, SerializerOptions);
            }
            catch
            {
                cachedRoot = null;
            }
        }

        cachedRoot ??= new();
        cachedRoot.Values ??= [];
        cachedRoot.Containers ??= [];
        return cachedRoot;
    }

    private static void SaveLocked(SettingsRoot root)
    {
        string filePath = GetSettingsFilePath();
        string json = JsonSerializer.Serialize(root, SerializerOptions);
        string tempPath = $"{filePath}.{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, filePath, true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Ignored
            }

            File.WriteAllText(filePath, json);
        }
    }

    private static TypedEntry Serialize(object value)
    {
        return value switch
        {
            byte v => CreateEntry("byte", JsonSerializer.SerializeToElement(v)),
            short v => CreateEntry("short", JsonSerializer.SerializeToElement(v)),
            ushort v => CreateEntry("ushort", JsonSerializer.SerializeToElement(v)),
            int v => CreateEntry("int", JsonSerializer.SerializeToElement(v)),
            uint v => CreateEntry("uint", JsonSerializer.SerializeToElement(v)),
            long v => CreateEntry("long", JsonSerializer.SerializeToElement(v)),
            ulong v => CreateEntry("ulong", JsonSerializer.SerializeToElement(v)),
            float v => CreateEntry("float", JsonSerializer.SerializeToElement(v)),
            double v => CreateEntry("double", JsonSerializer.SerializeToElement(v)),
            bool v => CreateEntry("bool", JsonSerializer.SerializeToElement(v)),
            char v => CreateEntry("char", JsonSerializer.SerializeToElement(v.ToString())),
            string v => CreateEntry("string", JsonSerializer.SerializeToElement(v)),
            DateTimeOffset v => CreateEntry("DateTimeOffset", JsonSerializer.SerializeToElement(v.ToString("O", CultureInfo.InvariantCulture))),
            TimeSpan v => CreateEntry("TimeSpan", JsonSerializer.SerializeToElement(v.ToString("c", CultureInfo.InvariantCulture))),
            Guid v => CreateEntry("Guid", JsonSerializer.SerializeToElement(v.ToString("D", CultureInfo.InvariantCulture))),
            Windows.Foundation.Point v => CreateEntry("Point", JsonSerializer.SerializeToElement(new PointData(v.X, v.Y))),
            Windows.Foundation.Size v => CreateEntry("Size", JsonSerializer.SerializeToElement(new SizeData(v.Width, v.Height))),
            Windows.Foundation.Rect v => CreateEntry("Rect", JsonSerializer.SerializeToElement(new RectData(v.X, v.Y, v.Width, v.Height))),
            ApplicationDataCompositeValue v => CreateEntry("Composite", SerializeComposite(v)),
            _ => throw new NotSupportedException($"Unsupported portable setting type: {value.GetType().FullName}"),
        };
    }

    private static JsonElement SerializeComposite(ApplicationDataCompositeValue composite)
    {
        Dictionary<string, TypedEntry> entries = [];
        foreach (KeyValuePair<string, object> pair in composite)
        {
            if (pair.Value is not null)
            {
                entries[pair.Key] = Serialize(pair.Value);
            }
        }

        return JsonSerializer.SerializeToElement(entries, SerializerOptions);
    }

    private static bool TryDeserialize(TypedEntry entry, out object? value)
    {
        try
        {
            switch (entry.Type)
            {
                case "byte":
                    value = entry.Value.GetByte();
                    return true;
                case "short":
                    value = entry.Value.GetInt16();
                    return true;
                case "ushort":
                    value = entry.Value.GetUInt16();
                    return true;
                case "int":
                    value = entry.Value.GetInt32();
                    return true;
                case "uint":
                    value = entry.Value.GetUInt32();
                    return true;
                case "long":
                    value = entry.Value.GetInt64();
                    return true;
                case "ulong":
                    value = entry.Value.GetUInt64();
                    return true;
                case "float":
                    value = entry.Value.GetSingle();
                    return true;
                case "double":
                    value = entry.Value.GetDouble();
                    return true;
                case "bool":
                    value = entry.Value.GetBoolean();
                    return true;
                case "char":
                    {
                        string? str = entry.Value.GetString();
                        value = !string.IsNullOrEmpty(str) ? str[0] : '\0';
                        return true;
                    }

                case "string":
                    value = entry.Value.GetString() ?? string.Empty;
                    return true;
                case "DateTimeOffset":
                    {
                        string? str = entry.Value.GetString();
                        if (DateTimeOffset.TryParseExact(str, "O", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out DateTimeOffset dto))
                        {
                            value = dto;
                            return true;
                        }

                        if (DateTimeOffset.TryParse(str, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dto))
                        {
                            value = dto;
                            return true;
                        }

                        break;
                    }

                case "TimeSpan":
                    {
                        string? str = entry.Value.GetString();
                        if (TimeSpan.TryParseExact(str, "c", CultureInfo.InvariantCulture, out TimeSpan ts))
                        {
                            value = ts;
                            return true;
                        }

                        if (TimeSpan.TryParse(str, CultureInfo.InvariantCulture, out ts))
                        {
                            value = ts;
                            return true;
                        }

                        break;
                    }

                case "Guid":
                    {
                        string? str = entry.Value.GetString();
                        if (Guid.TryParse(str, out Guid guid))
                        {
                            value = guid;
                            return true;
                        }

                        break;
                    }

                case "Point":
                    {
                        PointData? data = entry.Value.Deserialize<PointData>(SerializerOptions);
                        if (data is not null)
                        {
                            value = new Windows.Foundation.Point(data.X, data.Y);
                            return true;
                        }

                        break;
                    }

                case "Size":
                    {
                        SizeData? data = entry.Value.Deserialize<SizeData>(SerializerOptions);
                        if (data is not null)
                        {
                            value = new Windows.Foundation.Size(data.Width, data.Height);
                            return true;
                        }

                        break;
                    }

                case "Rect":
                    {
                        RectData? data = entry.Value.Deserialize<RectData>(SerializerOptions);
                        if (data is not null)
                        {
                            value = new Windows.Foundation.Rect(data.X, data.Y, data.Width, data.Height);
                            return true;
                        }

                        break;
                    }

                case "Composite":
                    {
                        Dictionary<string, TypedEntry>? entries = entry.Value.Deserialize<Dictionary<string, TypedEntry>>(SerializerOptions);
                        ApplicationDataCompositeValue composite = [];
                        if (entries is not null)
                        {
                            foreach (KeyValuePair<string, TypedEntry> pair in entries)
                            {
                                if (TryDeserialize(pair.Value, out object? child) && child is not null)
                                {
                                    composite[pair.Key] = child;
                                }
                            }
                        }

                        value = composite;
                        return true;
                    }
            }
        }
        catch
        {
            // Ignore malformed setting entry
        }

        value = null;
        return false;
    }

    private static TypedEntry CreateEntry(string type, JsonElement value)
    {
        return new()
        {
            Type = type,
            Value = value,
        };
    }

    private sealed class SettingsRoot
    {
        [JsonPropertyName("Values")]
        public Dictionary<string, TypedEntry> Values { get; set; } = [];

        [JsonPropertyName("Containers")]
        public Dictionary<string, Dictionary<string, TypedEntry>> Containers { get; set; } = [];
    }

    private sealed class TypedEntry
    {
        [JsonPropertyName("Type")]
        public string Type { get; set; } = string.Empty;

        [JsonPropertyName("Value")]
        public JsonElement Value { get; set; }
    }

    private sealed record PointData(double X, double Y);

    private sealed record SizeData(double Width, double Height);

    private sealed record RectData(double X, double Y, double Width, double Height);
}
