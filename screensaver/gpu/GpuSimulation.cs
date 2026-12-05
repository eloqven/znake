using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace Znake.Gpu
{
    /// <summary>
    /// Native bridge to the persistent GPU simulation runtime (ZnakeGpuRuntime.dll).
    /// Owns one D3D11 device on the selected adapter and a set of typed byte buffers
    /// that hold the complete ordered world across turns.
    /// </summary>
    internal static class GpuSimulation
    {
        private const string Dll = "ZnakeGpuRuntime.dll";

        internal const uint D3D11_BIND_SHADER_RESOURCE = 0x8;
        internal const uint D3D11_BIND_UNORDERED_ACCESS = 0x80;

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
        private delegate int CreateDeviceDelegate([MarshalAs(UnmanagedType.LPWStr)] string adapterName,
            [Out] StringBuilder report, uint reportCapacity);

        [DllImport(Dll, EntryPoint = "ZnakeGpuCreateDevice", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int CreateDevice(string adapterName, [Out] StringBuilder report, uint reportCapacity);

        [DllImport(Dll, EntryPoint = "ZnakeGpuReleaseDevice", ExactSpelling = true,
            CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        private static extern void ReleaseDevice();

        [DllImport(Dll, EntryPoint = "ZnakeGpuCreateBuffer", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int CreateBuffer(uint byteWidth, IntPtr initialData, out uint handle,
            [Out] StringBuilder report, uint reportCapacity, uint elementStride, uint bindFlags);

        [DllImport(Dll, EntryPoint = "ZnakeGpuDestroyBuffer", ExactSpelling = true,
            CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        private static extern void DestroyBuffer(uint handle);

        [DllImport(Dll, EntryPoint = "ZnakeGpuWriteBuffer", ExactSpelling = true,
            CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        private static extern int WriteBuffer(uint handle, IntPtr data, uint byteWidth);

        [DllImport(Dll, EntryPoint = "ZnakeGpuReadBuffer", ExactSpelling = true,
            CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        private static extern int ReadBuffer(uint handle, IntPtr data, uint byteWidth, out double readbackMs);

        [DllImport(Dll, EntryPoint = "ZnakeGpuBufferByteWidth", ExactSpelling = true,
            CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        private static extern int BufferByteWidth(uint handle, out uint byteWidth);

        [DllImport(Dll, EntryPoint = "ZnakeGpuAdapterInfo", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int AdapterInfo([Out] StringBuilder name, uint nameCapacity,
            out uint vendorId, out uint deviceId);

        [DllImport(Dll, EntryPoint = "ZnakeGpuCreateComputeShader", ExactSpelling = true,
            CharSet = CharSet.Ansi, CallingConvention = CallingConvention.Cdecl)]
        private static extern int CreateComputeShader(string source, string entry, string target, out uint handle,
            [MarshalAs(UnmanagedType.LPWStr)] [Out] StringBuilder report, uint reportCapacity);

        [DllImport(Dll, EntryPoint = "ZnakeGpuSetTurnParams", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeSetTurnParams(uint cellCount, uint snakeCount, uint vineCount,
            uint width, uint height, double night, double vineShrinkRate,
            uint randomState, uint fruitCount, uint browserBerryAi, uint preferBerryColors,
            [MarshalAs(UnmanagedType.LPWStr)] [Out] StringBuilder report, uint reportCapacity);

        [DllImport(Dll, EntryPoint = "ZnakeGpuRunTurn", ExactSpelling = true,
            CharSet = CharSet.Unicode, CallingConvention = CallingConvention.Cdecl)]
        private static extern int NativeRunTurn(uint shaderHandle, uint snakeHandle, uint cellHandle,
            uint fieldRawHandle, uint fieldPrevHandle, uint fruitHandle,
            uint snakeOutHandle, uint cellOutHandle, uint fruitOutHandle,
            uint groupX, uint groupY, uint groupZ, out double computeMs, out double readbackMs,
            [Out] StringBuilder report, uint reportCap);

        internal sealed class Device : IDisposable
        {
            private readonly string adapterName;
            private bool disposed;
            internal string AdapterDescription { get; private set; }
            internal uint VendorId { get; private set; }
            internal uint DeviceId { get; private set; }
            internal readonly Dictionary<uint, GpuBuffer> Buffers = new Dictionary<uint, GpuBuffer>();
                private uint? turnShaderHandle; // cached compiled turn shader

            // TurnParams mirrors the HLSL cbuffer in SimulationTurns.hlsl (56 bytes).
            // Field order/padding must match ZnakeGpuSetTurnParams in SimulationRuntime.cpp.
            [StructLayout(LayoutKind.Sequential)]
            private struct TurnParamsCs
            {
                public uint cellCount;
                public uint snakeCount;
                public uint vineCount;
                public uint width;
                public uint height;
                public uint pad0;            // aligns night to 8-byte boundary
                public double night;
                public double vineShrinkRate;
                public uint randomState;
                public uint fruitCount;
                public uint browserBerryAi;
                public uint preferBerryColors;
                public uint pad1;
                public uint pad2;
            }

            internal void SetTurnParams(uint cellCount, uint snakeCount, uint vineCount,
                uint width, uint height, double night, double vineShrinkRate,
                uint randomState, uint fruitCount, uint browserBerryAi, uint preferBerryColors)
            {
                if (disposed) throw new ObjectDisposedException("Device");
                var report = new StringBuilder(1024);
                int result = NativeSetTurnParams(cellCount, snakeCount, vineCount, width, height,
                    night, vineShrinkRate, randomState, fruitCount, browserBerryAi, preferBerryColors,
                    report, (uint)report.Capacity);
                if (result != 0) throw new InvalidOperationException("GPU turn params failed: " + report);
            }

            internal Device(string adapterName)
            {
                this.adapterName = adapterName;
                var report = new StringBuilder(1024);
                int result = CreateDevice(adapterName, report, (uint)report.Capacity);
                if (result != 0) throw new InvalidOperationException("GPU device creation failed: " + report);
                var info = new StringBuilder(256);
                uint vendor, device;
                if (AdapterInfo(info, (uint)info.Capacity, out vendor, out device) != 0)
                    throw new InvalidOperationException("Could not query the GPU adapter identity.");
                AdapterDescription = info.ToString();
                VendorId = vendor;
                DeviceId = device;
            }

            internal GpuBuffer CreateGpuBuffer(byte[] initialData, uint elementStride, uint bindFlags)
            {
                if (disposed) throw new ObjectDisposedException("Device");
                uint handle;
                var report = new StringBuilder(1024);
                IntPtr pinned = IntPtr.Zero;
                try
                {
                    if (initialData != null && initialData.Length > 0)
                    {
                        pinned = Marshal.AllocHGlobal(initialData.Length);
                        Marshal.Copy(initialData, 0, pinned, initialData.Length);
                    }
                    int result = CreateBuffer((uint)(initialData == null ? 1 : initialData.Length), pinned, out handle,
                        report, (uint)report.Capacity, elementStride, bindFlags);
                    if (result != 0) throw new InvalidOperationException("GPU buffer creation failed: " + report);
                    var buffer = new GpuBuffer(this, handle);
                    Buffers[handle] = buffer;
                    return buffer;
                }
                finally
                {
                    if (pinned != IntPtr.Zero) Marshal.FreeHGlobal(pinned);
                }
            }

            internal void RunTurn(string shaderFolder, GpuBuffer snakeBuf, GpuBuffer cellBuf,
                GpuBuffer fieldRawBuf, GpuBuffer fieldPrevBuf, GpuBuffer fruitBuf,
                GpuBuffer snakeOutBuf, GpuBuffer cellOutBuf, GpuBuffer fruitOutBuf,
                uint cellCount, uint snakeCount, uint vineCount,
                uint width, uint height, double night, double vineShrinkRate,
                uint randomState, uint fruitCount,
                uint browserBerryAi, uint preferBerryColors,
                uint groupX, uint groupY, uint groupZ, out double computeMs, out double readbackMs)
            {
                if (disposed) throw new ObjectDisposedException("Device");
                SetTurnParams(cellCount, snakeCount, vineCount, width, height,
                    night, vineShrinkRate, randomState, fruitCount, browserBerryAi, preferBerryColors);

                string mathPath = Path.Combine(shaderFolder, "SimulationMath.hlsli");
                string turnPath = Path.Combine(shaderFolder, "SimulationTurns.hlsl");
                if (!File.Exists(mathPath) || !File.Exists(turnPath))
                    throw new FileNotFoundException("GPU shader source not found in " + shaderFolder);
                string source = File.ReadAllText(mathPath) + "\n" + File.ReadAllText(turnPath);

                uint shaderHandle;
                int result;
                var creport = new StringBuilder(2048);
                if (!turnShaderHandle.HasValue)
                {
                    result = CreateComputeShader(source, "SimTurn", "cs_5_0", out shaderHandle,
                        creport, (uint)creport.Capacity);
                    if (result != 0) throw new InvalidOperationException("Compute shader compile failed: " + creport);
                    turnShaderHandle = shaderHandle;
                }
                else
                {
                    shaderHandle = turnShaderHandle.Value;
                }

                result = NativeRunTurn(shaderHandle, snakeBuf.Handle, cellBuf.Handle, fieldRawBuf.Handle,
                    fieldPrevBuf.Handle, fruitBuf.Handle,
                    snakeOutBuf.Handle, cellOutBuf.Handle, fruitOutBuf.Handle,
                    groupX, groupY, groupZ, out computeMs, out readbackMs, creport, (uint)creport.Capacity);
                if (result != 0) throw new InvalidOperationException("GPU turn dispatch failed: " + creport);
            }

            internal void DestroyBuffer(uint handle)
            {
                DestroyBuffer(handle);
                Buffers.Remove(handle);
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                foreach (var buffer in Buffers.Values) buffer.Dispose();
                Buffers.Clear();
                ReleaseDevice();
            }
        }

        internal sealed class GpuBuffer : IDisposable
        {
            private readonly Device device;
            private readonly uint handle;
            private bool disposed;
            internal uint Handle { get { return handle; } }
            internal uint ByteWidth { get; private set; }

            internal GpuBuffer(Device device, uint handle)
            {
                this.device = device;
                this.handle = handle;
                uint width;
                if (BufferByteWidth(handle, out width) != 0) throw new InvalidOperationException("Unknown GPU buffer.");
                ByteWidth = width;
            }

            internal void Write(byte[] data)
            {
                if (disposed) throw new ObjectDisposedException("GpuBuffer");
                if (data.Length > ByteWidth) throw new ArgumentOutOfRangeException("data",
                    "The write exceeds the GPU buffer capacity.");
                IntPtr pinned = Marshal.AllocHGlobal(data.Length);
                try
                {
                    Marshal.Copy(data, 0, pinned, data.Length);
                    int result = WriteBuffer(handle, pinned, (uint)data.Length);
                    if (result != 0) throw new InvalidOperationException("GPU buffer write failed.");
                }
                finally
                {
                    Marshal.FreeHGlobal(pinned);
                }
            }

            internal byte[] Read(out double readbackMs)
            {
                if (disposed) throw new ObjectDisposedException("GpuBuffer");
                var data = new byte[ByteWidth];
                IntPtr pinned = Marshal.AllocHGlobal(data.Length);
                try
                {
                    int result = ReadBuffer(handle, pinned, (uint)data.Length, out readbackMs);
                    if (result != 0) throw new InvalidOperationException("GPU buffer read failed.");
                    Marshal.Copy(pinned, data, 0, data.Length);
                }
                finally
                {
                    Marshal.FreeHGlobal(pinned);
                }
                return data;
            }

            public void Dispose()
            {
                if (disposed) return;
                disposed = true;
                device.DestroyBuffer(handle);
            }
        }
    }
}
