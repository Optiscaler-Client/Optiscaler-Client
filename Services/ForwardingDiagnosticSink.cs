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
/// Stable sink handed to every service at construction time. It forwards to whatever sink
/// <see cref="AppServices.UseDiagnostics"/> has wired, so services created before the UI adapter
/// (or reused across the whole process) still write diagnostics to the right place. Calls made
/// before wiring are discarded, exactly as with <see cref="NullDiagnosticSink"/>.
/// </summary>
public sealed class ForwardingDiagnosticSink : IDiagnosticSink
{
    private IDiagnosticSink _target = NullDiagnosticSink.Instance;

    internal IDiagnosticSink Target
    {
        set => _target = value ?? NullDiagnosticSink.Instance;
    }

    public void Log(string message) => _target.Log(message);

    public void Log(Func<string> messageFactory) => _target.Log(messageFactory);
}
