// SimulationMath.hlsli — shared GPU math primitives for the Znake D3D11 simulation.
// Mirrors the CPU Znake.Numbers / SaverRandom / Genome / FallProbability behavior
// bit-for-bit where those values feed gameplay decisions.
// Included by SimulationTurns.hlsl, SimulationEcology.hlsl, etc.

#ifndef ZNAKE_SIMULATION_MATH_HLSLI
#define ZNAKE_SIMULATION_MATH_HLSLI

precise double ZnakeUnit(double v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
precise double ZnakeSigned(double v) { return v < -1 ? -1 : (v > 1 ? 1 : v); }

// Mulberry32 — exact CPU sequence (Znake.Genes.SaverRandom).
struct ZnakeRng {
    uint state;
};
ZnakeRng ZnakeRngCreate(uint seed) {
    ZnakeRng r; r.state = seed; return r;
}
double ZnakeRngNext(ZnakeRng rng) {
    rng.state += 0x6D2B79F5u;
    uint value = rng.state;
    value = (value ^ (value >> 15)) * (value | 1u);
    value ^= value + (value ^ (value >> 7)) * (value | 61u);
    return (double)(value ^ (value >> 14)) / 4294967296.0;
}
int ZnakeRngIndex(ZnakeRng rng, int count) {
    return (int)(ZnakeRngNext(rng) * (double)count);
}
double ZnakeRngBetween(ZnakeRng rng, double low, double high) {
    return low + (high - low) * ZnakeRngNext(rng);
}

// Double-double arithmetic (D3D11 extended FP64 on RTX 2060).
struct ZnakeDd { double high; double low; };

ZnakeDd ZnakeDdNormalize(double high, double low) {
    precise double sum = high + low;
    ZnakeDd v; v.high = sum; v.low = low - (sum - high); return v;
}

ZnakeDd ZnakeDdAdd(ZnakeDd a, ZnakeDd b) {
    precise double sum = a.high + b.high;
    precise double moved = sum - a.high;
    precise double error = (a.high - (sum - moved)) + (b.high - moved);
    return ZnakeDdNormalize(sum, error + (a.low + b.low));
}

ZnakeDd ZnakeDdMultiply(ZnakeDd a, ZnakeDd b) {
    precise double high = a.high * b.high;
    precise double error = fma(a.high, b.high, -high);
    precise double low = error + (a.high * b.low + a.low * b.high);
    return ZnakeDdNormalize(high, low);
}

ZnakeDd ZnakeDdDivideByDouble(ZnakeDd n, double divisor) {
    precise double high = n.high / divisor;
    precise double low = (fma(-high, divisor, n.high) + n.low) / divisor;
    return ZnakeDdNormalize(high, low);
}

// Fall probability with double-double precision (matches probe FallWithDoubleDouble).
double ZnakeFallProbabilityDouble(double exponent) {
    if (exponent >= 356.0) return 1.0;
    ZnakeDd baseLog = { -0.0032925161143070713, 1.5031716176201375e-19 };
    ZnakeDd power = { exponent, 0.0 };
    ZnakeDd x = ZnakeDdMultiply(power, baseLog);
    ZnakeDd term = { 1.0, 0.0 }, sum = term;
    [unroll] for (uint n = 1; n <= 24; ++n) {
        term = ZnakeDdDivideByDouble(ZnakeDdMultiply(term, x), (double)n);
        sum = ZnakeDdAdd(sum, term);
    }
    [unroll] for (uint square = 0; square < 5; ++square) sum = ZnakeDdMultiply(sum, sum);
    double roundedPower = sum.high;
    precise double result = 1.0 - roundedPower;
    return result;
}

// CPU fall = 1 - Math.Pow(0.9, exponent); used when double-double is not required.
// (Kept for reference; double-double is used for decisions.)
// double ZnakeFallProbabilitySingle(double exponent) {
//     return 1.0 - pow(0.9, exponent);
// }

// Gene expression (Znake.Genome.Express / Snake.EffectiveGene).
// factor = max(0, 1 + Unit(night) * NightBoost); clamp to [0, ArithmeticHeadroom].
double ZnakeGeneExpress(double value, double adjustment, double night, double nightBoost) {
    precise double factor = 1.0 + ZnakeUnit(night) * nightBoost;
    if (factor == 0.0) return 0.0;
    precise double v = (value + adjustment) * factor;
    const double headroom = 1.7976931348623157e+308 / 1099511627776.0; // Double.MaxValue / 2^40
    if (v < 0) return 0;
    if (v > headroom) return headroom;
    return v;
}

double ZnakeGeneEffective(double value, double night, double nightBoost, bool isNightBoostGene) {
    return isNightBoostGene ? ZnakeGeneExpress(value, 0.0, night, nightBoost) : value;
}

#endif
