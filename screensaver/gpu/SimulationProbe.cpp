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
    const D3D_FEATURE_LEVEL levels[] = { D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0 };
    ComPtr<ID3D11Device> device;
    ComPtr<ID3D11DeviceContext> context;
    D3D_FEATURE_LEVEL level{};
    Check(D3D11CreateDevice(adapter.Get(), D3D_DRIVER_TYPE_UNKNOWN, nullptr, 0, levels,
        ARRAYSIZE(levels), D3D11_SDK_VERSION, &device, &level, &context), "D3D11 hardware device creation");
    D3D11_FEATURE_DATA_DOUBLES doubles{};
    Check(device->CheckFeatureSupport(D3D11_FEATURE_DOUBLES, &doubles, sizeof(doubles)), "FP64 capability check");
    if (!doubles.DoublePrecisionFloatShaderOps)
        throw std::runtime_error("The selected adapter does not support FP64 shader operations.");
    D3D11_FEATURE_DATA_D3D11_OPTIONS options{};
    Check(device->CheckFeatureSupport(D3D11_FEATURE_D3D11_OPTIONS, &options, sizeof(options)), "D3D11 options check");
    if (!options.ExtendedDoublesShaderInstructions)
        throw std::runtime_error("The selected adapter does not support extended FP64 shader operations.");

    ComPtr<ID3DBlob> bytecode, diagnostics;
    HRESULT result = D3DCompile(Shader, sizeof(Shader) - 1, "Znake simulation probe", nullptr, nullptr,
        "main", "cs_5_0", D3DCOMPILE_ENABLE_STRICTNESS | D3DCOMPILE_WARNINGS_ARE_ERRORS, 0, &bytecode, &diagnostics);
    if (FAILED(result) && diagnostics)
        throw std::runtime_error(std::string(static_cast<const char*>(diagnostics->GetBufferPointer()),
            diagnostics->GetBufferSize()));
    Check(result, "Shader compilation");
    ComPtr<ID3D11ComputeShader> shader;
    Check(device->CreateComputeShader(bytecode->GetBufferPointer(), bytecode->GetBufferSize(), nullptr, &shader), "Compute shader creation");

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
    D3D11_BUFFER_DESC desc{ sizeof(source), D3D11_USAGE_DEFAULT, D3D11_BIND_UNORDERED_ACCESS, 0,
        D3D11_RESOURCE_MISC_BUFFER_STRUCTURED, sizeof(Cell) };
    D3D11_SUBRESOURCE_DATA initial{ source.data(), 0, 0 };
    ComPtr<ID3D11Buffer> buffer, staging;
    Check(device->CreateBuffer(&desc, &initial, &buffer), "Test board allocation");
    D3D11_BUFFER_DESC readback{ sizeof(source), D3D11_USAGE_STAGING, 0, D3D11_CPU_ACCESS_READ, 0, 0 };
    Check(device->CreateBuffer(&readback, nullptr, &staging), "Readback buffer allocation");
    ComPtr<ID3D11UnorderedAccessView> view;
    D3D11_UNORDERED_ACCESS_VIEW_DESC uav{};
    uav.ViewDimension = D3D11_UAV_DIMENSION_BUFFER;
    uav.Buffer.NumElements = Cells;
    Check(device->CreateUnorderedAccessView(buffer.Get(), &uav, &view), "Test board binding");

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
    const auto frequency = ReadQuery<D3D11_QUERY_DATA_TIMESTAMP_DISJOINT>(context.Get(), disjoint.Get());
    const auto before = ReadQuery<UINT64>(context.Get(), start.Get());
    const auto after = ReadQuery<UINT64>(context.Get(), end.Get());

    ID3D11UnorderedAccessView* empty = nullptr;
    context->CSSetUnorderedAccessViews(0, 1, &empty, nullptr);
    LARGE_INTEGER readStart, readEnd, clock;
    QueryPerformanceFrequency(&clock);
    QueryPerformanceCounter(&readStart);
    context->CopyResource(staging.Get(), buffer.Get());
    D3D11_MAPPED_SUBRESOURCE mapped{};
    Check(context->Map(staging.Get(), 0, D3D11_MAP_READ, 0, &mapped), "Test board readback");
    std::array<Cell, Cells> actual;
    std::memcpy(actual.data(), mapped.pData, sizeof(actual));
    context->Unmap(staging.Get(), 0);
    QueryPerformanceCounter(&readEnd);
    Check(device->GetDeviceRemovedReason(), "GPU health check");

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
    if (frequency.Disjoint || !frequency.Frequency || after < before)
        throw std::runtime_error("GPU returned invalid timing data.");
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
        doubleDecisionDifferences, Cells / 2,
        (after - before) * 1000.0 / frequency.Frequency,
        (readEnd.QuadPart - readStart.QuadPart) * 1000.0 / clock.QuadPart);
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
