using System;
using System.Runtime.InteropServices;
using System.Text;

namespace Znake.Headless
{
    internal static class SimulationProbe
    {
        internal const string DefaultAdapter = "NVIDIA GeForce RTX 2060";
        internal const string GpuUnavailable = "Complete-turn GPU simulation is unavailable. The hardware probe is available through --probe-gpu.";
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate double FallReference(double exponent);

        [DllImport("ZnakeGpuProbe.dll", EntryPoint = "ZnakeProbeV1", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory | DllImportSearchPath.System32)]
        private static extern int Probe(string adapter, FallReference fallReference, [Out] StringBuilder report, uint capacity);

        internal static bool Run(string adapter, out string message)
        {
            var report = new StringBuilder(2048);
            try
            {
                int result = Probe(adapter, World.FallProbability, report, (uint)report.Capacity);
                message = report.ToString();
                return result == 0;
            }
            catch (DllNotFoundException)
            {
                message = "The GPU probe bridge could not load. Build it with screensaver/gpu/build.ps1.";
            }
            catch (BadImageFormatException)
            {
                message = "The GPU probe bridge requires the x64 headless runner.";
            }
            catch (EntryPointNotFoundException)
            {
                message = "The GPU probe bridge is incompatible. Rebuild it with screensaver/gpu/build.ps1.";
            }
            return false;
        }
    }
}
