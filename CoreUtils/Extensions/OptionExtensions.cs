using System;
using System.Collections.Generic;
using System.CommandLine;
using System.Text;

namespace CoreUtils.Extensions
{
    public static class OptionExtensions
    {
        public static Option<string> WithValidateSet(this Option<string> option, params string[] allowedValues) { option.AcceptOnlyFromAmong(allowedValues); return option; }
        public static Option<string> WithValidateSetIgnoreCase(this Option<string> option, params string[] allowedValues) { option.Validators.Add(result => { if (result.Tokens.Count == 0) return; var value = result.Tokens[0].Value; if (!allowedValues.Contains(value, StringComparer.OrdinalIgnoreCase)) { result.AddError($"Invalid value '{value}'. Allowed values: {string.Join(", ", allowedValues)}"); } }); return option; }
        public static Option<T> Required<T>(this Option<T> option) { option.Required = true; return option; }
        public static Option<T> Description<T>(this Option<T> option, string description) { option.Description = description; return option; }
    }
}
