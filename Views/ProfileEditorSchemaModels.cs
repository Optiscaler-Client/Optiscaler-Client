// OptiScaler Client - A frontend for managing OptiScaler installations
// Copyright (C) 2026 Agustín Montaña (Agustinm28)
//
// This program is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
//
// This program is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
// GNU General Public License for more details.
//
// You should have received a copy of the GNU General Public License
// along with this program. If not, see <https://www.gnu.org/licenses/>.

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Controls;

namespace OptiscalerClient.Views
{
    public class SettingsSchema
    {
        public LayoutSettings? Layout { get; set; }
        public System.Collections.Generic.List<SchemaSection>? Sections { get; set; }
    }

    public class LayoutSettings
    {
        public int MaxColumns { get; set; } = 3;
        public double ColumnGap { get; set; } = 16;
        public double RowGap { get; set; } = 16;
        public double CardMinWidth { get; set; } = 260;
        public double CardMaxWidth { get; set; } = 420;
        public System.Collections.Generic.List<LayoutBreakpoint>? Breakpoints { get; set; } = new();
    }

    public class LayoutBreakpoint
    {
        public double MinWidth { get; set; }
        public int Columns { get; set; } = 1;
    }

    public class SchemaSection
    {
        public string? Name { get; set; }
        public int Rows { get; set; } = 1;
        public int Columns { get; set; } = 1;
        public System.Collections.Generic.List<SchemaSetting>? Settings { get; set; }
    }

    public class SchemaSetting
    {
        public string? Key { get; set; }
        public string? Label { get; set; }
        public string? Tooltip { get; set; }
        public string? ControlType { get; set; }
        public System.Collections.Generic.List<OptionEntry>? Options { get; set; }
        public int Row { get; set; } = 0;
        public int Column { get; set; } = 0;
        public System.Collections.Generic.List<string>? AppliesTo { get; set; }
    }

    public class SettingControlRef
    {
        public SettingControlRef(Control control, Func<string> valueGetter, System.Collections.Generic.List<string>? appliesTo = null)
        {
            Control = control;
            ValueGetter = valueGetter;
            AppliesTo = appliesTo;
        }

        public Control Control { get; }
        public Func<string> ValueGetter { get; }
        public System.Collections.Generic.List<string>? AppliesTo { get; }
    }

    [JsonConverter(typeof(OptionEntryConverter))]
    public class OptionEntry
    {
        public string? Value { get; set; }
        public string? Label { get; set; }
    }

    public class OptionEntryConverter : JsonConverter<OptionEntry>
    {
        public override OptionEntry Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return new OptionEntry { Value = reader.GetString() };
            }

            if (reader.TokenType == JsonTokenType.StartObject)
            {
                using var doc = JsonDocument.ParseValue(ref reader);
                var root = doc.RootElement;
                string? value = null;
                if (root.TryGetProperty("Value", out var valueProp))
                {
                    value = valueProp.GetString();
                }
                else if (root.TryGetProperty("Key", out var keyProp))
                {
                    value = keyProp.GetString();
                }

                string? label = null;
                if (root.TryGetProperty("Label", out var labelProp))
                {
                    label = labelProp.GetString();
                }

                return new OptionEntry { Value = value, Label = label };
            }

            throw new JsonException("Invalid option entry format.");
        }

        public override void Write(Utf8JsonWriter writer, OptionEntry value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            writer.WriteString("Value", value.Value);
            if (!string.IsNullOrWhiteSpace(value.Label))
            {
                writer.WriteString("Label", value.Label);
            }
            writer.WriteEndObject();
        }
    }

    public class OptionItem
    {
        public OptionItem(string value, string label)
        {
            Value = value;
            Label = label;
        }

        public string Value { get; }
        public string Label { get; }

        public override string ToString() => Label;
    }
}
