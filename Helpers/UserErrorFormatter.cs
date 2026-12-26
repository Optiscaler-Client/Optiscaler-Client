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

using System.Globalization;

namespace OptiscalerClient.Helpers
{
    /// <summary>
    /// Builds the user-facing detail text shown inside error dialogs. Views keep the localized
    /// title and message prefix as normal <c>Txt*</c> resources and pass the exception detail
    /// through here, so inner exceptions and blank messages are handled consistently everywhere
    /// instead of each call site hand-building <c>ex.Message + inner</c> strings.
    /// </summary>
    public static class UserErrorFormatter
    {
        /// <summary>Returns the exception message followed by any distinct inner exception
        /// messages on separate lines, falling back to the exception type name for blank errors.</summary>
        public static string Describe(Exception exception)
        {
            ArgumentNullException.ThrowIfNull(exception);

            var message = exception.Message?.Trim() ?? string.Empty;
            for (var inner = exception.InnerException; inner != null; inner = inner.InnerException)
            {
                var innerMessage = inner.Message?.Trim();
                if (string.IsNullOrEmpty(innerMessage) ||
                    string.Equals(innerMessage, message, StringComparison.Ordinal))
                    continue;

                message = message.Length == 0 ? innerMessage : $"{message}\n{innerMessage}";
            }

            return message.Length == 0 ? exception.GetType().Name : message;
        }

        /// <summary>Formats a localized <c>Txt...Format</c> resource with
        /// <see cref="Describe"/> as its single <c>{0}</c> argument.</summary>
        public static string Format(string format, Exception exception)
        {
            ArgumentNullException.ThrowIfNull(format);
            return string.Format(CultureInfo.CurrentCulture, format, Describe(exception));
        }
    }
}
