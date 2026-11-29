#include <windows.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <map>
#include <stdexcept>
#include <string>

using Microsoft::WRL::ComPtr;

namespace {

constexpr UINT InvalidHandle = 0xFFFFFFFFu;

struct BufferSlot {
    ComPtr<ID3D11Buffer> buffer;
    UINT byteWidth = 0;
};

ComPtr<ID3D11Device> g_device;
ComPtr<IDXGIAdapter1> g_adapter;
ComPtr<ID3D11DeviceContext> g_context;
std::map<UINT, BufferSlot> g_buffers;
UINT g_nextHandle = 1;
wchar_t g_report[1024] = {};

void Check(HRESULT result, const char* operation) {
    if (SUCCEEDED(result)) return;
    char message[256];
    sprintf_s(message, "%s failed (HRESULT 0x%08lX)", operation, static_cast<unsigned long>(result));
    throw std::runtime_error(message);
}

ComPtr<IDXGIAdapter1> SelectAdapter(const wchar_t* name) {
    ComPtr<IDXGIFactory1> factory;
    Check(CreateDXGIFactory1(IID_PPV_ARGS(&factory)), "DXGI factory creation");
    ComPtr<IDXGIAdapter1> selected;
    for (UINT index = 0;; ++index) {
        ComPtr<IDXGIAdapter1> candidate;
        HRESULT result = factory->EnumAdapters1(index, &candidate);
        if (result == DXGI_ERROR_NOT_FOUND) break;
        Check(result, "Adapter enumeration");
        DXGI_ADAPTER_DESC1 info{};
        Check(candidate->GetDesc1(&info), "Adapter description");
        if ((info.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0) continue;
        if (name != nullptr && _wcsicmp(info.Description, name) != 0) continue;
        if (selected) throw std::runtime_error("The adapter name matches more than one hardware device.");
        selected = candidate;
    }
    if (!selected) {
        if (name != nullptr) throw std::runtime_error("The requested hardware adapter was not found.");
        throw std::runtime_error("No hardware adapter was found.");
    }
    return selected;
}

D3D_FEATURE_LEVEL OpenDevice(IDXGIAdapter1* adapter) {
    const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    D3D_FEATURE_LEVEL level{};
    Check(D3D11CreateDevice(adapter, D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, levels,
        ARRAYSIZE(levels), D3D11_SDK_VERSION, &g_device, &level, &g_context), "D3D11 hardware device creation");
    return level;
}

ComPtr<ID3D11Buffer> CreateByteBuffer(ID3D11Device* device, UINT byteWidth, const void* initialData) {
    if (byteWidth == 0) byteWidth = 1;
    const D3D11_BUFFER_DESC desc{
        byteWidth, D3D11_USAGE_DEFAULT,
        D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_UNORDERED_ACCESS, 0,
        D3D11_RESOURCE_MISC_BUFFER_STRUCTURED, 1
    };
    const D3D11_SUBRESOURCE_DATA data{ initialData, 0, 0 };
    ComPtr<ID3D11Buffer> buffer;
    Check(device->CreateBuffer(&desc, initialData ? &data : nullptr, &buffer), "GPU byte buffer allocation");
    return buffer;
}

ComPtr<ID3D11Buffer> CreateStagingBuffer(ID3D11Device* device, UINT byteWidth) {
    const D3D11_BUFFER_DESC desc{ byteWidth, D3D11_USAGE_STAGING, 0, D3D11_CPU_ACCESS_READ | D3D11_CPU_ACCESS_WRITE, 0, 0 };
    ComPtr<ID3D11Buffer> staging;
    Check(device->CreateBuffer(&desc, nullptr, &staging), "GPU staging buffer allocation");
    return staging;
}

double ReadbackMs(ID3D11Device* device, ID3D11DeviceContext* context, ID3D11Buffer* source, void* result) {
    D3D11_BUFFER_DESC desc{};
    source->GetDesc(&desc);
    ComPtr<ID3D11Buffer> staging = CreateStagingBuffer(device, desc.ByteWidth);

    LARGE_INTEGER frequency, start, end;
    QueryPerformanceFrequency(&frequency);
    QueryPerformanceCounter(&start);
    context->CopyResource(staging.Get(), source);
    D3D11_MAPPED_SUBRESOURCE mapped{};
    Check(context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped), "GPU buffer readback map");
    std::memcpy(result, mapped.pData, desc.ByteWidth);
    context->Unmap(staging.Get(), 0);
    Check(device->GetDeviceRemovedReason(), "GPU health check");
    QueryPerformanceCounter(&end);
    return (end.QuadPart - start.QuadPart) * 1000.0 / frequency.QuadPart;
}

} // namespace

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuCreateDevice(const wchar_t* adapterName,
    wchar_t* report, unsigned reportCapacity) {
    if (!report || !reportCapacity) return 1;
    try {
        g_adapter = adapterName != nullptr ? SelectAdapter(adapterName) : SelectAdapter(nullptr);
        DXGI_ADAPTER_DESC1 info{};
        Check(g_adapter->GetDesc1(&info), "Adapter description");
        OpenDevice(g_adapter.Get());
        swprintf_s(report, reportCapacity,
            L"%ls (PCI vendor %04X, device %04X)",
            info.Description, info.VendorId, info.DeviceId);
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(report, reportCapacity, L"%ls: %hs", adapterName ? adapterName : L"default", error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) void __cdecl ZnakeGpuReleaseDevice() {
    g_buffers.clear();
    g_nextHandle = 1;
    g_context.Reset();
    g_device.Reset();
    g_adapter.Reset();
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuCreateBuffer(UINT byteWidth, const void* initialData,
    UINT* handleOut) {
    if (!handleOut) return 1;
    try {
        if (!g_device) throw std::runtime_error("The GPU device has not been created.");
        UINT handle = g_nextHandle++;
        auto buffer = CreateByteBuffer(g_device.Get(), byteWidth, initialData);
        g_buffers[handle] = { buffer, byteWidth };
        *handleOut = handle;
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(g_report, 1024, L"%hs", error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) void __cdecl ZnakeGpuDestroyBuffer(UINT handle) {
    if (handle == InvalidHandle) return;
    auto it = g_buffers.find(handle);
    if (it != g_buffers.end()) g_buffers.erase(it);
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuWriteBuffer(UINT handle, const void* data, UINT byteWidth) {
    if (!data) return 1;
    try {
        auto it = g_buffers.find(handle);
        if (it == g_buffers.end()) throw std::runtime_error("The GPU buffer handle is unknown.");
        if (byteWidth > it->second.byteWidth)
            throw std::runtime_error("The write exceeds the GPU buffer capacity.");
        g_context->UpdateSubresource(it->second.buffer.Get(), 0, nullptr, data, 0, 0);
        Check(g_device->GetDeviceRemovedReason(), "GPU health check");
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(g_report, 1024, L"%hs", error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuReadBuffer(UINT handle, void* data, UINT byteWidth,
    double* readbackMs) {
    if (!data) return 1;
    try {
        auto it = g_buffers.find(handle);
        if (it == g_buffers.end()) throw std::runtime_error("The GPU buffer handle is unknown.");
        if (byteWidth > it->second.byteWidth)
            throw std::runtime_error("The read exceeds the GPU buffer capacity.");
        double ms = ReadbackMs(g_device.Get(), g_context.Get(), it->second.buffer.Get(), data);
        if (readbackMs) *readbackMs = ms;
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(g_report, 1024, L"%hs", error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuBufferByteWidth(UINT handle, UINT* byteWidthOut) {
    if (!byteWidthOut) return 1;
    auto it = g_buffers.find(handle);
    if (it == g_buffers.end()) return 1;
    *byteWidthOut = it->second.byteWidth;
    return 0;
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuAdapterInfo(wchar_t* name, UINT nameCapacity,
    UINT* vendorId, UINT* deviceId) {
    if (!g_adapter) return 1;
    DXGI_ADAPTER_DESC1 info{};
    if (g_adapter->GetDesc1(&info) != S_OK) return 1;
    if (name && nameCapacity) {
        wcscpy_s(name, nameCapacity, info.Description);
    }
    if (vendorId) *vendorId = info.VendorId;
    if (deviceId) *deviceId = info.DeviceId;
    return 0;
}
