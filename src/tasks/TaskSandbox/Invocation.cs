// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.Json.Serialization;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace Microsoft.DotNet.TaskSandbox
{
    /// <summary>One task invocation, written by the wrapper into the staging root for the host.</summary>
    internal sealed class Invocation
    {
        public string TaskName { get; set; } = "";
        public string AssemblyPath { get; set; } = "";
        public string TypeName { get; set; } = "";
        public bool Pure { get; set; }
        public string DotNetHost { get; set; } = "";
        public string FrameworkVersion { get; set; } = "";
        public string MSBuildDirectory { get; set; } = "";
        public string ProjectDirectory { get; set; } = "";
        public string ExecutionRoot { get; set; } = "";
        public List<string> ImageDirectories { get; set; } = new();
        public List<string> Inputs { get; set; } = new();
        public List<string> Outputs { get; set; } = new();
        public List<Parameter> Parameters { get; set; } = new();
        public string ProjectFileOfTaskNode { get; set; } = "";
        public int LineNumberOfTaskNode { get; set; }
        public int ColumnNumberOfTaskNode { get; set; }
        public bool ContinueOnError { get; set; }
        public bool IsRunningMultipleNodes { get; set; }
        public Dictionary<string, string> GlobalProperties { get; set; } = new();
    }

    /// <summary>The host's report: replayed log events, the task's return value and its outputs.</summary>
    internal sealed class Result
    {
        public bool Success { get; set; }
        public bool AllowFailureWithoutError { get; set; }
        public List<LoggedEvent> Events { get; set; } = new();
        public List<Parameter> Outputs { get; set; } = new();
    }

    internal sealed class LoggedEvent
    {
        public string Kind { get; set; } = "";
        public string? Subcategory { get; set; }
        public string? Code { get; set; }
        public string? File { get; set; }
        public int LineNumber { get; set; }
        public int ColumnNumber { get; set; }
        public int EndLineNumber { get; set; }
        public int EndColumnNumber { get; set; }
        public string? Message { get; set; }
        public string? HelpKeyword { get; set; }
        public string? SenderName { get; set; }

        // MessageImportance; kept as int so the DTOs load before Microsoft.Build.Framework resolves.
        public int Importance { get; set; }
    }

    /// <summary>A task parameter value. Items and metadata travel in MSBuild-escaped form.</summary>
    internal sealed class Parameter
    {
        public string Name { get; set; } = "";
        public List<Item>? Items { get; set; }
        public List<string>? Values { get; set; }
    }

    internal sealed class Item
    {
        public string Spec { get; set; } = "";
        public Dictionary<string, string> Metadata { get; set; } = new();
    }

    [JsonSerializable(typeof(Invocation))]
    [JsonSerializable(typeof(Result))]
    internal sealed partial class SandboxJson : JsonSerializerContext
    {
    }

    /// <summary>Converts task parameter values to and from <see cref="Parameter"/>.</summary>
    internal static class ParameterValues
    {
        public static bool IsSupported(Type type)
        {
            Type element = type.IsArray ? type.GetElementType()! : type;
            return element == typeof(string)
                || element == typeof(ITaskItem)
                || (element.IsValueType && element.Assembly == typeof(object).Assembly);
        }

        public static Parameter Write(string name, Type type, object value)
        {
            var parameter = new Parameter { Name = name };
            Type element = type.IsArray ? type.GetElementType()! : type;
            IEnumerable values = type.IsArray ? (IEnumerable)value : new[] { value };
            if (element == typeof(ITaskItem))
            {
                parameter.Items = new List<Item>();
                foreach (ITaskItem? item in values)
                {
                    if (item is not null)
                    {
                        parameter.Items.Add(ToItem(item));
                    }
                }
            }
            else
            {
                parameter.Values = new List<string>();
                foreach (object? v in values)
                {
                    parameter.Values.Add(Convert.ToString(v, CultureInfo.InvariantCulture) ?? "");
                }
            }

            return parameter;
        }

        public static object? Read(Parameter parameter, Type type)
        {
            Type element = type.IsArray ? type.GetElementType()! : type;
            Array values;
            if (element == typeof(ITaskItem))
            {
                List<Item> items = parameter.Items ?? new List<Item>();
                values = Array.CreateInstance(element, items.Count);
                for (int i = 0; i < items.Count; i++)
                {
                    values.SetValue(new TaskItem(items[i].Spec, items[i].Metadata), i);
                }
            }
            else
            {
                List<string> strings = parameter.Values ?? new List<string>();
                values = Array.CreateInstance(element, strings.Count);
                for (int i = 0; i < strings.Count; i++)
                {
                    values.SetValue(element == typeof(string) ? strings[i] : Convert.ChangeType(strings[i], element, CultureInfo.InvariantCulture), i);
                }
            }

            if (type.IsArray)
            {
                return values;
            }

            return values.Length == 1 ? values.GetValue(0) : null;
        }

        public static IEnumerable<string> Strings(Parameter parameter)
        {
            if (parameter.Items is not null)
            {
                foreach (Item item in parameter.Items)
                {
                    yield return item.Spec;
                    foreach (string value in item.Metadata.Values)
                    {
                        yield return value;
                    }
                }
            }

            if (parameter.Values is not null)
            {
                foreach (string value in parameter.Values)
                {
                    yield return value;
                }
            }
        }

        private static Item ToItem(ITaskItem item)
        {
            var result = new Item();
            if (item is ITaskItem2 escaped)
            {
                result.Spec = escaped.EvaluatedIncludeEscaped;
                foreach (DictionaryEntry entry in escaped.CloneCustomMetadataEscaped())
                {
                    result.Metadata[(string)entry.Key] = (string?)entry.Value ?? "";
                }
            }
            else
            {
                result.Spec = Escape(item.ItemSpec);
                foreach (DictionaryEntry entry in item.CloneCustomMetadata())
                {
                    result.Metadata[(string)entry.Key] = Escape((string?)entry.Value ?? "");
                }
            }

            return result;
        }

        // MSBuild's escaping: %XX for each of % * ? @ $ ( ) ; '
        private static string Escape(string value)
        {
            if (value.AsSpan().IndexOfAny("%*?@$();'") < 0)
            {
                return value;
            }

            var builder = new StringBuilder(value.Length + 8);
            foreach (char c in value)
            {
                if ("%*?@$();'".Contains(c))
                {
                    builder.Append('%').Append(((int)c).ToString("X2", CultureInfo.InvariantCulture));
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }
    }
}
