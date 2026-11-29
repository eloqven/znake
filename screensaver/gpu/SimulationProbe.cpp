#include <windows.h>
#include <d3d11.h>
#include <d3dcompiler.h>
#include <dxgi.h>
#include <wrl/client.h>
#include <array>
#include <cmath>
#include <cstdio>
#include <cstdint>
#include <cwchar>
#include <cstring>
#include <stdexcept>
#include <string>

using Microsoft::WRL::ComPtr;

namespace {
constexpr unsigned Cells = 1024;
using FallReference = double(__cdecl *)(double);
struct Cell {
    uint32_t state, low, high, fall, fallLow, fallHigh;
};

const char Shader[] = R"(
struct Cell {
    uint state, low, high, fall, fallLow, fallHigh;
};
RWStructuredBuffer<Cell> board : register(u0);

struct DoubleDouble {
    double high;
    double low;
};

DoubleDouble Normalize(double high, double low) {
    precise double sum = high + low;
    DoubleDouble value = { sum, low - (sum - high) };
    return value;
}

DoubleDouble Add(DoubleDouble first, DoubleDouble second) {
    precise double sum = first.high + second.high;
    precise double moved = sum - first.high;
    precise double error = (first.high - (sum - moved)) + (second.high - moved);
    return Normalize(sum, error + (first.low + second.low));
}

DoubleDouble Multiply(DoubleDouble first, DoubleDouble second) {
    precise double high = first.high * second.high;
    precise double error = fma(first.high, second.high, -high);
    precise double low = error + (first.high * second.low + first.low * second.high);
    return Normalize(high, low);
}

DoubleDouble Divide(DoubleDouble number, double divisor) {
    precise double high = number.high / divisor;
    precise double low = (fma(-high, divisor, number.high) + number.low) / divisor;
    return Normalize(high, low);
}

double FallWithDoubleDouble(double exponent) {
    const double saturationExponent = 356.0L;
    if (exponent >= saturationExponent) return 1.0L;

    // High and low parts of ln(the binary64 value 0.9) / 32.
    DoubleDouble baseLog = { -0.0032925161143070713L, 1.5031716176201375e-19L };
    DoubleDouble power = { exponent, 0.0L };
    DoubleDouble x = Multiply(power, baseLog);
    DoubleDouble term = { 1.0L, 0.0L }, sum = term;
    [unroll]
    for (uint n = 1; n <= 24; ++n) {
        term = Divide(Multiply(term, x), double(n));
        sum = Add(sum, term);
    }
    [unroll]
    for (uint square = 0; square < 5; ++square) sum = Multiply(sum, sum);
    double roundedPower = sum.high;
    precise double result = 1.0L - roundedPower;
    return result;
}

[numthreads(64, 1, 1)]
void main(uint3 id : SV_DispatchThreadID) {
    Cell cell = board[id.x];
    uint state = cell.state + 0x6D2B79F5u;
    uint value = (state ^ (state >> 15)) * (state | 1u);
    value ^= value + (value ^ (value >> 7)) * (value | 61u);
    precise double next = asdouble(cell.low, cell.high) + double(id.x + 1u) * asdouble(0u, 0x3d700000u);
    asuint(next, cell.low, cell.high);
    const double exponent = asdouble(cell.fallLow, cell.fallHigh);
    cell.state = value ^ (value >> 14);
    cell.fall = asuint(1.0f - pow(0.9f, float(exponent)));
    asuint(FallWithDoubleDouble(exponent), cell.fallLow, cell.fallHigh);
    board[id.x] = cell;
}
)";

struct LayerSegment {
    UINT cell, orderLow, orderHigh;
};
static_assert(sizeof(LayerSegment) == 12);

const char LayerShader[] = R"(
cbuffer BoardSize : register(b0) {
    uint cellCount, segmentCount, headCount, dispatchRowStride;
};
StructuredBuffer<uint3> segments : register(t0);
StructuredBuffer<uint> heads : register(t1);
StructuredBuffer<uint> linksForRead : register(t2);
RWStructuredBuffer<uint> links : register(u0);
RWStructuredBuffer<uint> result : register(u1);

[numthreads(64, 1, 1)]
void BuildLayers(uint3 id : SV_DispatchThreadID) {
    uint index = id.x + id.y * dispatchRowStride;
    if (index >= segmentCount) return;
    uint cell = segments[index].x;
    uint previous;
    // Zero terminates the chain. Each link stores a 1-based segment index.
    InterlockedExchange(links[cell], index + 1u, previous);
    links[cellCount + index] = previous;
    InterlockedAdd(result[cell], 1u);
}

[numthreads(64, 1, 1)]
void RankHeads(uint3 id : SV_DispatchThreadID) {
    uint index = id.x + id.y * dispatchRowStride;
    if (index >= headCount) return;
    uint3 head = segments[heads[index]];
    uint rank = 0u;
    for (uint link = linksForRead[head.x]; link != 0u; link = linksForRead[cellCount + link - 1u]) {
        uint3 other = segments[link - 1u];
        bool below = asint(other.z) < asint(head.z) || (other.z == head.z && other.y < head.y);
        if (below) ++rank;
    }
    result[cellCount + index] = rank;
}
)";

void Check(HRESULT result, const char* operation) {
    if (SUCCEEDED(result)) return;
    char message[200];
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
        if ((info.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) || _wcsicmp(info.Description, name) != 0) continue;
        if (selected) throw std::runtime_error("The adapter name matches more than one hardware device.");
        selected = candidate;
    }
    if (!selected) throw std::runtime_error("The requested hardware adapter was not found.");
    return selected;
}

D3D_FEATURE_LEVEL OpenDevice(IDXGIAdapter1* adapter, ComPtr<ID3D11Device>& device,
    ComPtr<ID3D11DeviceContext>& context) {
    const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    D3D_FEATURE_LEVEL level{};
    Check(D3D11CreateDevice(adapter, D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, levels,
        ARRAYSIZE(levels), D3D11_SDK_VERSION, &device, &level, &context), "D3D11 hardware device creation");
    return level;
}

ComPtr<ID3D11ComputeShader> CompileShader(ID3D11Device* device, const char* source,
    size_t length, const char* entry) {
    ComPtr<ID3DBlob> bytecode, diagnostics;
    HRESULT result = D3DCompile(source, length, entry, nullptr, nullptr,
        entry, "cs_5_0", D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_WARNINGS_ARE_ERRORS, 0, &bytecode, &diagnostics);
    if (FAILED(result) && diagnostics)
        throw std::runtime_error(std::string(static_cast<const char*>(diagnostics->GetBufferPointer()),
            diagnostics->GetBufferSize()));
    Check(result, "Shader compilation");
    ComPtr<ID3D11ComputeShader> shader;
    Check(device->CreateComputeShader(bytecode->GetBufferPointer(), bytecode->GetBufferSize(), nullptr, &shader),
        "Compute shader creation");
    return shader;
}

ComPtr<ID3D11Buffer> StructuredBuffer(ID3D11Device* device, UINT count, UINT stride,
    UINT bindings, const void* initial = nullptr) {
    if (count == 0) count = 1; // D3D11 still needs a bound resource when a pass has no entries.
    if (count > UINT_MAX / stride) throw std::runtime_error("The GPU buffer is too large.");
    const D3D11_BUFFER_DESC desc{ count * stride, D3D11_USAGE_DEFAULT, bindings, 0,
        D3D11_RESOURCE_MISC_BUFFER_STRUCTURED, stride };
    const D3D11_SUBRESOURCE_DATA data{ initial, 0, 0 };
    ComPtr<ID3D11Buffer> buffer;
    Check(device->CreateBuffer(&desc, initial ? &data : nullptr, &buffer), "GPU buffer allocation");
    return buffer;
}

ComPtr<ID3D11UnorderedAccessView> UnorderedView(ID3D11Device* device, ID3D11Buffer* buffer) {
    D3D11_BUFFER_DESC desc{};
    buffer->GetDesc(&desc);
    D3D11_UNORDERED_ACCESS_VIEW_DESC viewDesc{};
    viewDesc.ViewDimension = D3D11_UAV_DIMENSION_BUFFER;
    viewDesc.Buffer.NumElements = desc.ByteWidth / desc.StructureByteStride;
    ComPtr<ID3D11UnorderedAccessView> view;
    Check(device->CreateUnorderedAccessView(buffer, &viewDesc, &view), "GPU unordered view creation");
    return view;
}

ComPtr<ID3D11ShaderResourceView> ShaderView(ID3D11Device* device, ID3D11Buffer* buffer) {
    D3D11_BUFFER_DESC desc{};
    buffer->GetDesc(&desc);
    D3D11_SHADER_RESOURCE_VIEW_DESC viewDesc{};
    viewDesc.ViewDimension = D3D11_SRV_DIMENSION_BUFFER;
    viewDesc.Buffer.NumElements = desc.ByteWidth / desc.StructureByteStride;
    ComPtr<ID3D11ShaderResourceView> view;
    Check(device->CreateShaderResourceView(buffer, &viewDesc, &view), "GPU shader view creation");
    return view;
}

ComPtr<ID3D11Query> Query(ID3D11Device* device, D3D11_QUERY type) {
    D3D11_QUERY_DESC desc{ type, 0 };
    ComPtr<ID3D11Query> query;
    Check(device->CreateQuery(&desc, &query), "Timing query creation");
    return query;
}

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

double Readback(ID3D11Device* device, ID3D11DeviceContext* context, ID3D11Buffer* buffer, void* result) {
    D3D11_BUFFER_DESC source{};
    buffer->GetDesc(&source);
    const D3D11_BUFFER_DESC desc{ source.ByteWidth, D3D11_USAGE_STAGING, 0, D3D11_CPU_ACCESS_READ, 0, 0 };
    ComPtr<ID3D11Buffer> staging;
    Check(device->CreateBuffer(&desc, nullptr, &staging), "GPU readback buffer allocation");

    LARGE_INTEGER readStart, readEnd, clock;
    QueryPerformanceFrequency(&clock);
    QueryPerformanceCounter(&readStart);
    context->CopyResource(staging.Get(), buffer);
    D3D11_MAPPED_SUBRESOURCE mapped{};
    Check(context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped), "GPU buffer readback");
    std::memcpy(result, mapped.pData, source.ByteWidth);
    context->Unmap(staging.Get(), 0);
    QueryPerformanceCounter(&readEnd);
    Check(device->GetDeviceRemovedReason(), "GPU health check");
    return (readEnd.QuadPart - readStart.QuadPart) * 1000.0 / clock.QuadPart;
}

uint32_t Mix(uint32_t state) {
    state += 0x6D2B79F5u;
    uint32_t value = (state ^ (state >> 15)) * (state | 1u);
    value ^= value + (value ^ (value >> 7)) * (value | 61u);
    return value ^ (value >> 14);
}

void Probe(const wchar_t* name, FallReference fallReference, wchar_t* report, unsigned capacity) {
    auto adapter = SelectAdapter(name);
    DXGI_ADAPTER_DESC1 info{};
    Check(adapter->GetDesc1(&info), "Adapter description");
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> context;
    const auto level = OpenDevice(adapter.Get(), device, context);
    D3D11_FEATURE_DATA_DOUBLES doubles{};
    Check(device->CheckFeatureSupport(D3D11_FEATURE_DOUBLES, &doubles, sizeof(doubles)), "FP64 capability check");
    if (!doubles.DoublePrecisionFloatShaderOps)
        throw std::runtime_error("The selected adapter does not support FP64 shader operations.");
    D3D11_FEATURE_DATA_D3D11_OPTIONS options{};
    Check(device->CheckFeatureSupport(D3D11_FEATURE_D3D11_OPTIONS, &options, sizeof(options)), "D3D11 options check");
    if (!options.ExtendedDoublesShaderInstructions)
        throw std::runtime_error("The selected adapter does not support extended FP64 shader operations.");

    auto shader = CompileShader(device.Get(), Shader, sizeof(Shader) - 1, "main");

    std::array<Cell, Cells> source{};
    std::array<double, Cells> exponents;
    for (unsigned i = 0; i < Cells; ++i) {
        double exponent = i / 128.0;
        if (i == Cells / 2 - 1) exponent = 356.0;
        else if (i >= Cells / 2) {
            const double draw = Mix(i) / 4294967296.0;
            const double target = std::log1p(-draw) / std::log(0.9);
            const double drop = fmax(1.0, ceil(target / 2));
            const double susceptibility = target / drop - 1;
            exponent = drop * (1 + susceptibility);
        }
        exponents[i] = exponent;
        uint64_t bits;
        std::memcpy(&bits, &exponent, sizeof(bits));
        source[i] = { i >= Cells / 2 ? i : i * 2654435761u, 0, 0x3ff00000u, 0,
            static_cast<uint32_t>(bits), static_cast<uint32_t>(bits >> 32) };
    }
    auto buffer = StructuredBuffer(device.Get(), Cells, sizeof(Cell), D3D11_BIND_UNORDERED_ACCESS, source.data());
    auto view = UnorderedView(device.Get(), buffer.Get());

    auto disjoint = Query(device.Get(), D3D11_QUERY_TIMESTAMP_DISJOINT);
    auto start = Query(device.Get(), D3D11_QUERY_TIMESTAMP);
    auto end = Query(device.Get(), D3D11_QUERY_TIMESTAMP);
    context->CSSetShader(shader.Get(), nullptr, 0);
    ID3D11UnorderedAccessView* bound[] = { view.Get() };
    context->CSSetUnorderedAccessViews(0, 1, bound, nullptr);
    context->Begin(disjoint.Get());
    context->End(start.Get());
    context->Dispatch(Cells / 64, 1, 1);
    context->End(end.Get());
    context->End(disjoint.Get());
    ID3D11UnorderedAccessView* empty = nullptr;
    context->CSSetUnorderedAccessViews(0, 1, &empty, nullptr);

    const double dispatchMs = ComputeMilliseconds(context.Get(), disjoint.Get(), start.Get(), end.Get());
    std::array<Cell, Cells> actual;
    const double readbackMs = Readback(device.Get(), context.Get(), buffer.Get(), actual.data());

    unsigned floatDifferences = 0, doubleDifferences = 0, doubleDecisionDifferences = 0, probabilityDifferences = 0;
    double worstFloatError = 0, worstDoubleError = 0;
    constexpr double DrawCount = 4294967296.0;
    for (unsigned i = 0; i < Cells; ++i) {
        double precise;
        const uint64_t bits = (uint64_t(actual[i].high) << 32) | actual[i].low;
        std::memcpy(&precise, &bits, sizeof(precise));
        if (actual[i].state != Mix(source[i].state) || precise != 1 + (i + 1) * std::ldexp(1.0, -40))
            throw std::runtime_error("The GPU board did not match the CPU integer and FP64 reference.");
        float probability;
        std::memcpy(&probability, &actual[i].fall, sizeof(probability));
        const uint64_t fallBits = (uint64_t(actual[i].fallHigh) << 32) | actual[i].fallLow;
        double fp64;
        std::memcpy(&fp64, &fallBits, sizeof(fp64));
        const double reference = fallReference(exponents[i]);
        if (fp64 != reference) ++probabilityDifferences;
        worstFloatError = fmax(worstFloatError, fabs(reference - probability));
        worstDoubleError = fmax(worstDoubleError, fabs(reference - fp64));
        if (ceil(reference * DrawCount) != ceil(double(probability) * DrawCount)) ++floatDifferences;
        if (ceil(reference * DrawCount) != ceil(fp64 * DrawCount)) ++doubleDifferences;
        const double draw = actual[i].state / DrawCount;
        if (i >= Cells / 2 && (draw < reference) != (draw < fp64)) ++doubleDecisionDifferences;
    }
    swprintf_s(report, capacity,
        L"%ls (PCI vendor %04X, device %04X, D3D feature level %04X)\n"
        L"%u board cells match the CPU integer RNG mix and FP64 add/multiply reference. Extended FP64: %ls.\n"
        L"Shader pow(float): %u/%u fall thresholds differ on the 32-bit RNG grid, max error %.9g.\n"
        L"Double-double fall approximation: %u/%u thresholds differ, %u probabilities differ, max error %.9g.\n"
        L"Double-double approximation changed %u/%u seeded fall decisions near RNG decision boundaries.\n"
        L"Test dispatch %.3f ms, GPU-to-host copy/map %.3f ms. These timings are for the probe board.",
        info.Description, info.VendorId, info.DeviceId, static_cast<unsigned>(level), Cells,
        options.ExtendedDoublesShaderInstructions ? L"supported" : L"unavailable",
        floatDifferences, Cells, worstFloatError, doubleDifferences, Cells, probabilityDifferences, worstDoubleError,
        doubleDecisionDifferences, Cells / 2, dispatchMs, readbackMs);
}

constexpr UINT LayerThreads = 64;
constexpr UINT MaxGroups = D3D11_CS_DISPATCH_MAX_THREAD_GROUPS_PER_DIMENSION;

void DispatchLayers(ID3D11DeviceContext* context, UINT count) {
    if (count == 0) return;
    const UINT groups = (count - 1) / LayerThreads + 1;
    context->Dispatch(groups < MaxGroups ? groups : MaxGroups, (groups - 1) / MaxGroups + 1, 1);
}

void ComputeLayers(const wchar_t* name, const LayerSegment* segments, UINT segmentCount, const UINT* heads,
    UINT headCount, UINT cellCount, UINT* values, double& dispatchMs, double& readbackMs) {
    if (cellCount == 0 || segmentCount > UINT_MAX - cellCount || headCount > UINT_MAX - cellCount)
        throw std::runtime_error("The checkpoint board exceeds the GPU buffer size.");
    auto adapter = SelectAdapter(name);
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> context;
    OpenDevice(adapter.Get(), device, context);

    auto build = CompileShader(device.Get(), LayerShader, sizeof(LayerShader) - 1, "BuildLayers");
    auto rank = CompileShader(device.Get(), LayerShader, sizeof(LayerShader) - 1, "RankHeads");
    auto segmentBuffer = StructuredBuffer(device.Get(), segmentCount, sizeof(LayerSegment),
        D3D11_BIND_SHADER_RESOURCE, segments);
    auto headBuffer = StructuredBuffer(device.Get(), headCount, sizeof(UINT), D3D11_BIND_SHADER_RESOURCE, heads);
    auto linkBuffer = StructuredBuffer(device.Get(), cellCount + segmentCount, sizeof(UINT),
        D3D11_BIND_SHADER_RESOURCE | D3D11_BIND_UNORDERED_ACCESS);
    auto resultBuffer = StructuredBuffer(device.Get(), cellCount + headCount, sizeof(UINT), D3D11_BIND_UNORDERED_ACCESS);

    auto segmentView = ShaderView(device.Get(), segmentBuffer.Get());
    auto headView = ShaderView(device.Get(), headBuffer.Get());
    auto linkRead = ShaderView(device.Get(), linkBuffer.Get());
    auto linkWrite = UnorderedView(device.Get(), linkBuffer.Get());
    auto resultView = UnorderedView(device.Get(), resultBuffer.Get());

    const UINT size[] = { cellCount, segmentCount, headCount, LayerThreads * MaxGroups };
    const D3D11_BUFFER_DESC constantDesc{ sizeof(size), D3D11_USAGE_IMMUTABLE, D3D11_BIND_CONSTANT_BUFFER, 0, 0, 0 };
    const D3D11_SUBRESOURCE_DATA constantData{ size, 0, 0 };
    ComPtr<ID3D11Buffer> constants;
    Check(device->CreateBuffer(&constantDesc, &constantData, &constants), "GPU board size allocation");

    auto disjoint = Query(device.Get(), D3D11_QUERY_TIMESTAMP_DISJOINT);
    auto start = Query(device.Get(), D3D11_QUERY_TIMESTAMP);
    auto end = Query(device.Get(), D3D11_QUERY_TIMESTAMP);
    context->Begin(disjoint.Get());
    context->End(start.Get());

    const UINT zeros[4]{};
    context->ClearUnorderedAccessViewUint(linkWrite.Get(), zeros);
    context->ClearUnorderedAccessViewUint(resultView.Get(), zeros);
    ID3D11Buffer* constantBuffers[] = { constants.Get() };
    context->CSSetConstantBuffers(0, ARRAYSIZE(constantBuffers), constantBuffers);
    ID3D11ShaderResourceView* data[] = { segmentView.Get(), headView.Get() };
    context->CSSetShaderResources(0, ARRAYSIZE(data), data);
    ID3D11UnorderedAccessView* write[] = { linkWrite.Get(), resultView.Get() };
    context->CSSetUnorderedAccessViews(0, ARRAYSIZE(write), write, nullptr);
    context->CSSetShader(build.Get(), nullptr, 0);
    DispatchLayers(context.Get(), segmentCount);

    // The rank pass reads the completed cell chains from the first dispatch.
    ID3D11UnorderedAccessView* emptyViews[2]{};
    context->CSSetUnorderedAccessViews(0, 1, emptyViews, nullptr);
    ID3D11ShaderResourceView* completedLinks[] = { linkRead.Get() };
    context->CSSetShaderResources(2, 1, completedLinks);
    context->CSSetShader(rank.Get(), nullptr, 0);
    DispatchLayers(context.Get(), headCount);
    context->End(end.Get());
    context->End(disjoint.Get());
    context->CSSetUnorderedAccessViews(0, ARRAYSIZE(emptyViews), emptyViews, nullptr);

    dispatchMs = ComputeMilliseconds(context.Get(), disjoint.Get(), start.Get(), end.Get());
    readbackMs = Readback(device.Get(), context.Get(), resultBuffer.Get(), values);
}
}

extern "C" __declspec(dllexport) int __cdecl ZnakeProbeV1(const wchar_t* adapter, FallReference fallReference,
    wchar_t* report, unsigned capacity) {
    if (!adapter || !fallReference || !report || !capacity) return 1;
    try {
        Probe(adapter, fallReference, report, capacity);
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(report, capacity, L"%ls: %hs", adapter, error.what());
        return 1;
    }
}

extern "C" __declspec(dllexport) int __cdecl ZnakeBoardLayersV2(const wchar_t* adapter,
    const LayerSegment* segments, UINT segmentCount, const UINT* heads, UINT headCount,
    UINT cellCount, UINT* values, double* dispatchMs, double* readbackMs, wchar_t* report, UINT capacity) {
    if (!adapter || !values || !dispatchMs || !readbackMs || !report || !capacity ||
        (segmentCount != 0 && !segments) || (headCount != 0 && !heads)) return 1;
    try {
        ComputeLayers(adapter, segmentCount == 0 ? nullptr : segments, segmentCount,
            headCount == 0 ? nullptr : heads, headCount, cellCount, values, *dispatchMs, *readbackMs);
        return 0;
    } catch (const std::exception& error) {
        swprintf_s(report, capacity, L"%ls: %hs", adapter, error.what());
        return 1;
    }
}
