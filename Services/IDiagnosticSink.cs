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

namespace OptiscalerClient.Services;

/// <summary>
/// Logging seam that replaces direct calls to the UI debug window. Production wires the
/// Views-side adapter at startup; headless tests can capture diagnostics or use a null sink.
/// The factory overload keeps expensive message formatting lazy, as the old UI log call did.
/// </summary>
public interface IDiagnosticSink
{
    void Log(string message);

    void Log(Func<string> messageFactory);
}
