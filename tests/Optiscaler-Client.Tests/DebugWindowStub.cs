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

namespace OptiscalerClient.Views;

/// <summary>
/// Test-only stand-in for the Avalonia debug window. Production helpers only call the two
/// static Log overloads, so linking the real window (and its UI dependencies) is unnecessary.
/// </summary>
internal static class DebugWindow
{
    public static void Log(string message) { }

    public static void Log(Func<string> messageFactory) { }
}
