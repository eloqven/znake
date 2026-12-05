#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <wrl/client.h>
#include <cstdio>
#include <cstdint>
#include <cstring>
#include <map>
#include <stdexcept>
#include <string>
#include <vector>

using Microsoft::WRL::ComPtr;

namespace {

constexpr UINT InvalidHandle = 0xFFFFFFFFu;

struct BufferSlot {
    ComPtr<ID3D11Buffer> buffer;
    UINT byteWidth = 0;
    UINT elementStride = 1;
    UINT bindFlags = 0;
};

ComPtr<ID3D11Device> g_device;
ComPtr<IDXGIAdapter1> g_adapter;
ComPtr<ID3D11DeviceContext> g_context;
std::map<UINT, BufferSlot> g_buffers;
UINT g_nextHandle = 1;
wchar_t g_report[1024] = {};

std::map<UINT, ComPtr<ID3D11ComputeShader>> g_computeShaders;
UINT g_nextShader = 1;

// TurnParams constant buffer (register b0 in SimulationTurns.hlsl)
ComPtr<ID3D11Buffer> g_turnParamsBuffer;
UINT g_turnParamsByteWidth = 0;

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

ComPtr<ID3D11Buffer> CreateByteBuffer(ID3D11Device* device, UINT byteWidth, UINT elementStride,
    UINT bindFlags, const void* initialData) {
    if (byteWidth == 0) byteWidth = 1;
    auto tryCreate = [&](UINT misc, UINT stride) -> ComPtr<ID3D11Buffer> {
        const D3D11_BUFFER_DESC desc{
            byteWidth, D3D11_USAGE_DEFAULT, bindFlags, 0, misc, stride
        };
        const D3D11_SUBRESOURCE_DATA data{ initialData, 0, 0 };
        ComPtr<ID3D11Buffer> buffer;
        HRESULT hr = device->CreateBuffer(&desc, initialData ? &data : nullptr, &buffer);
        if (SUCCEEDED(hr)) return buffer;
        throw std::runtime_error("GPU byte buffer allocation failed.");
    };
    try {
        if (elementStride > 1) {
            return tryCreate(D3D11_RESOURCE_MISC_BUFFER_STRUCTURED, elementStride);
        }
        return tryCreate(0, 1);
    } catch (const std::exception&) {
        // Fall back to a plain byte buffer if the structured layout is not accepted.
        return tryCreate(0, 1);
    }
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
    UINT* handleOut, wchar_t* report, UINT reportCapacity, UINT elementStride, UINT bindFlags) {
    if (!handleOut || !report || !reportCapacity) return 1;
    try {
        if (!g_device) throw std::runtime_error("The GPU device has not been created.");
        UINT handle = g_nextHandle++;
        auto buffer = CreateByteBuffer(g_device.Get(), byteWidth, elementStride, bindFlags, initialData);
        g_buffers[handle] = { buffer, byteWidth, elementStride, bindFlags };
        *handleOut = handle;
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(report, reportCapacity, L"%hs", error.what());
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

namespace {
template<typename T>
T ReadQuery(ID3D11DeviceContext* context, ID3D11Query* query) {
    T data{};
    const auto deadline = GetTickCount64() + 5000;
    HRESULT result;
    while ((result = context->GetData(query, &data, sizeof(data), 0)) == S_FALSE) {
        if (GetTickCount64() >= deadline) throw std::runtime_error("GPU timing query timed out.");
        Sleep(1);
    }
    Check(result, "GPU timing readback");
    return data;
}

double ComputeMilliseconds(ID3D11DeviceContext* context, ID3D11Query* disjoint,
    ID3D11Query* start, ID3D11Query* end) {
    const auto timing = ReadQuery<D3D11_QUERY_DATA_TIMESTAMP_DISJOINT>(context, disjoint);
    const auto before = ReadQuery<UINT64>(context, start);
    const auto after = ReadQuery<UINT64>(context, end);
    if (timing.Disjoint || timing.Frequency == 0 || after < before)
        throw std::runtime_error("GPU returned invalid timing data.");
    return (after - before) * 1000.0 / timing.Frequency;
}

ComPtr<ID3D11Query> Query(ID3D11Device* device, D3D11_QUERY type) {
    D3D11_QUERY_DESC desc{ type, 0 };
    ComPtr<ID3D11Query> q;
    Check(device->CreateQuery(&desc, &q), "Query creation");
    return q;
}
} // namespace

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuCreateComputeShader(const char* source,
    const char* entry, const char* target, UINT* handleOut, wchar_t* report, UINT reportCapacity) {
    if (!source || !entry || !target || !handleOut || !report || !reportCapacity) return 1;
    try {
        if (!g_device) throw std::runtime_error("The GPU device has not been created.");
        ComPtr<ID3DBlob> bytecode, diagnostics;
        HRESULT hr = D3DCompile(source, strlen(source), entry, nullptr, nullptr,
            entry, target, D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_WARNINGS_ARE_ERRORS, 0,
            &bytecode, &diagnostics);
        if (FAILED(hr)) {
            if (diagnostics) {
                swprintf_s(report, reportCapacity, L"%hs",
                    static_cast<const char*>(diagnostics->GetBufferPointer()));
            } else {
                swprintf_s(report, reportCapacity, L"D3DCompile failed (HRESULT 0x%08lX)",
                    static_cast<unsigned long>(hr));
            }
            throw std::runtime_error("Compute shader compilation failed.");
        }
        ComPtr<ID3D11ComputeShader> shader;
        Check(g_device->CreateComputeShader(bytecode->GetBufferPointer(),
            bytecode->GetBufferSize(), nullptr, &shader), "Compute shader creation");
        UINT handle = g_nextShader++;
        g_computeShaders[handle] = shader;
        *handleOut = handle;
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(g_report, 1024, L"%hs", error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuSetTurnParams(
    UINT cellCount, UINT snakeCount, UINT vineCount, UINT width, UINT height,
    double night, double vineShrinkRate,
    UINT randomState, UINT fruitCount, UINT browserBerryAi, UINT preferBerryColors,
    wchar_t* report, UINT reportCapacity) {
    if (!report || !reportCapacity) return 1;
    try {
        if (!g_device) throw std::runtime_error("The GPU device has not been created.");

        // TurnParams layout must exactly match SimulationTurns.hlsl cbuffer.
        // HLSL cbuffer packs scalars at 4-byte boundaries and doubles at 8-byte
        // boundaries; the layout is: 4 uints, pad, 2 doubles, 4 uints = 56 bytes.
        struct TurnParams {
            UINT cellCount;       // 0
            UINT snakeCount;      // 4
            UINT vineCount;       // 8
            UINT width;           // 12
            UINT height;          // 16
            UINT pad0;            // 20 (pad to align night at 24)
            double night;         // 24
            double vineShrinkRate;// 32
            UINT randomState;     // 40
            UINT fruitCount;      // 44
            UINT browserBerryAi;  // 48
            UINT preferBerryColors;// 52
            UINT pad1;            // 56 - pad to 16-byte multiple (D3D11 constant buffer)
            UINT pad2;            // 60
        };
        static_assert(sizeof(TurnParams) == 64, "TurnParams must be 64 bytes");

        TurnParams params{};
        params.cellCount = cellCount;
        params.snakeCount = snakeCount;
        params.vineCount = vineCount;
        params.width = width;
        params.height = height;
        params.night = night;
        params.vineShrinkRate = vineShrinkRate;
        params.randomState = randomState;
        params.fruitCount = fruitCount;
        params.browserBerryAi = browserBerryAi;
        params.preferBerryColors = preferBerryColors;

        const UINT byteWidth = sizeof(TurnParams);
        if (!g_turnParamsBuffer || g_turnParamsByteWidth != byteWidth) {
            D3D11_BUFFER_DESC desc{};
            desc.ByteWidth = byteWidth;
            desc.Usage = D3D11_USAGE_DEFAULT;
            desc.BindFlags = D3D11_BIND_CONSTANT_BUFFER;
            desc.CPUAccessFlags = 0;
            desc.MiscFlags = 0;
            desc.StructureByteStride = 0;
            D3D11_SUBRESOURCE_DATA initData{};
            initData.pSysMem = &params;
            ComPtr<ID3D11Buffer> cb;
            Check(g_device->CreateBuffer(&desc, &initData, &cb), "TurnParams constant buffer creation");
            g_turnParamsBuffer = cb;
            g_turnParamsByteWidth = byteWidth;
        } else {
            g_context->UpdateSubresource(g_turnParamsBuffer.Get(), 0, nullptr, &params, 0, 0);
            Check(g_device->GetDeviceRemovedReason(), "GPU health check");
        }
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(report, reportCapacity, L"%hs", error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) int __cdecl ZnakeGpuRunTurn(UINT shaderHandle,
    UINT snakeHandle, UINT cellHandle, UINT fieldRawHandle, UINT fieldPrevHandle,
    UINT fruitHandle,
    UINT snakeOutHandle, UINT cellOutHandle, UINT fruitOutHandle,
    UINT groupX, UINT groupY, UINT groupZ,
    double* computeMs, double* readbackMs, wchar_t* report, UINT reportCap) {
    if (!report || !reportCap) return 1;
    try {
        if (!g_device || !g_context) throw std::runtime_error("The GPU device has not been created.");
        auto shaderIt = g_computeShaders.find(shaderHandle);
        if (shaderIt == g_computeShaders.end()) throw std::runtime_error("The compute shader handle is unknown.");
        auto slot = [&](UINT h) -> const BufferSlot& {
            auto it = g_buffers.find(h);
            if (it == g_buffers.end()) throw std::runtime_error("Unknown GPU buffer handle.");
            return it->second;
        };
        auto buf = [&](UINT h) -> ID3D11Buffer* { return slot(h).buffer.Get(); };

        UINT srvHandles[5] = { snakeHandle, cellHandle, fieldRawHandle, fieldPrevHandle, fruitHandle };
        ID3D11ShaderResourceView* srvViews[5];
        for (int i = 0; i < 5; ++i) {
            ID3D11Buffer* b = buf(srvHandles[i]);
            D3D11_BUFFER_DESC bd{}; b->GetDesc(&bd);
            D3D11_SHADER_RESOURCE_VIEW_DESC desc{}; desc.ViewDimension = D3D11_SRV_DIMENSION_BUFFER;
            UINT stride = slot(srvHandles[i]).elementStride;
            desc.Buffer.NumElements = (stride > 1 && bd.ByteWidth % stride == 0) ? bd.ByteWidth / stride : 1;
            ComPtr<ID3D11ShaderResourceView> view;
            Check(g_device->CreateShaderResourceView(b, &desc, &view), "SRV creation");
            srvViews[i] = view.Detach();
        }

        UINT uavHandles[3] = { snakeOutHandle, cellOutHandle, fruitOutHandle };
        ID3D11UnorderedAccessView* uavViews[3];
        for (int i = 0; i < 3; ++i) {
            ID3D11Buffer* b = buf(uavHandles[i]);
            D3D11_BUFFER_DESC bd{}; b->GetDesc(&bd);
            D3D11_UNORDERED_ACCESS_VIEW_DESC desc{}; desc.ViewDimension = D3D11_UAV_DIMENSION_BUFFER;
            UINT stride = slot(uavHandles[i]).elementStride;
            desc.Buffer.NumElements = (stride > 1 && bd.ByteWidth % stride == 0) ? bd.ByteWidth / stride : 1;
            ComPtr<ID3D11UnorderedAccessView> view;
            Check(g_device->CreateUnorderedAccessView(b, &desc, &view), "UAV creation");
            uavViews[i] = view.Detach();
        }

        if (g_turnParamsBuffer) {
            ID3D11Buffer* cbs[1] = { g_turnParamsBuffer.Get() };
            g_context->CSSetConstantBuffers(0, 1, cbs);
        }

        g_context->CSSetShader(shaderIt->second.Get(), nullptr, 0);
        g_context->CSSetShaderResources(0, 5, srvViews);
        g_context->CSSetUnorderedAccessViews(0, 3, uavViews, nullptr);

        auto disjoint = Query(g_device.Get(), D3D11_QUERY_TIMESTAMP_DISJOINT);
        auto start = Query(g_device.Get(), D3D11_QUERY_TIMESTAMP);
        auto end = Query(g_device.Get(), D3D11_QUERY_TIMESTAMP);
        g_context->Begin(disjoint.Get());
        g_context->End(start.Get());
        g_context->Dispatch(groupX, groupY, groupZ);
        g_context->End(end.Get());
        g_context->End(disjoint.Get());

        ID3D11ShaderResourceView* nullSrvs[5] = { nullptr, nullptr, nullptr, nullptr, nullptr };
        ID3D11UnorderedAccessView* nullUavs[3] = { nullptr, nullptr, nullptr };
        g_context->CSSetShaderResources(0, 5, nullSrvs);
        g_context->CSSetUnorderedAccessViews(0, 3, nullUavs, nullptr);
        g_context->CSSetShader(nullptr, nullptr, 0);
        for (int i = 0; i < 5; ++i) if (srvViews[i]) srvViews[i]->Release();
        for (int i = 0; i < 3; ++i) if (uavViews[i]) uavViews[i]->Release();

        if (computeMs) *computeMs = ComputeMilliseconds(g_context.Get(), disjoint.Get(), start.Get(), end.Get());

        // Read back snakeOut, cellOut, fruitOut (host explicitly ZnakeGpuReadBuffer's them later;
        // here we just touch them to confirm residency and report timing).
        UINT snakeByteWidth = 0, cellByteWidth = 0, fruitByteWidth = 0;
        if (ZnakeGpuBufferByteWidth(snakeOutHandle, &snakeByteWidth) != 0) throw std::runtime_error("snakeOut width");
        if (ZnakeGpuBufferByteWidth(cellOutHandle, &cellByteWidth) != 0) throw std::runtime_error("cellOut width");
        if (ZnakeGpuBufferByteWidth(fruitOutHandle, &fruitByteWidth) != 0) throw std::runtime_error("fruitOut width");
        std::vector<uint8_t> snakeData(snakeByteWidth), cellData(cellByteWidth), fruitData(fruitByteWidth);
        double r1 = ReadbackMs(g_device.Get(), g_context.Get(), buf(snakeOutHandle), snakeData.data());
        double r2 = ReadbackMs(g_device.Get(), g_context.Get(), buf(cellOutHandle), cellData.data());
        double r3 = ReadbackMs(g_device.Get(), g_context.Get(), buf(fruitOutHandle), fruitData.data());
        if (readbackMs) *readbackMs = r1 + r2 + r3;

        Check(g_device->GetDeviceRemovedReason(), "GPU health check");
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(report, reportCap, L"%hs", error.what());
        return 1;
    }
}
