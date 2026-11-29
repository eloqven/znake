// SimulationTurns.hlsl — ordered per-snake movement turn for the Znake GPU simulation.
// Ports Snake.Advance / MoveAndSample (CPU World.Advance inner loop) to D3D11 compute.
// Includes SimulationMath.hlsli for RNG / fall / gene primitives.

#include "SimulationMath.hlsli"

struct Cell { int x, y; };
static const Cell CellDirections[4] = { {1,0}, {0,1}, {-1,0}, {0,-1} };

// Packed per-snake state (mirrors Znake.Snake fields that drive a turn).
struct GpuSnake {
    uint  id;
    uint  resident;
    uint  genes[42];          // Gene.Count
    double learned[42];
    uint  bodyCount;
    uint  bodyX[64];          // clamped max body length for buffer layout
    uint  bodyY[64];
    uint  heading;
    double energy;
    uint  saving;
    uint  pendingGrowth;
    double stress;
    double smoothedStress;
    double saturatedFor;
    double assimilation;
    uint  hasStressColor;
    double stressColorR, stressColorG, stressColorB;
    double differentFor;
    double driftColorR, driftColorG, driftColorB;
    double speed;
    double motion;
    double sprintRemaining;
    uint  exiting;
    uint  entering;
    uint  staysInArena;
    uint  laidEggAtLength;
    uint  dependentParentIdLow, dependentParentIdHigh;
    uint  reachedParent;
    double splitHeadOpacity, splitTailOpacity;
    double idleColorSeconds, tailGrowthWait;
    uint  consecutiveMissedMoves;
    double highStressSeconds, recentStressSpike;
    uint  lastFruitTickLow, lastFruitTickHigh;
    uint  lastFruitWasPoisonous;
    uint  moves;
    uint  mood;
    uint  lastMovingGene;
    double skinR, skinG, skinB;
    double birthColorR, birthColorG, birthColorB;
    uint  mutatedChannels;
};

// Per-cell board occupancy for collision/layer queries (one slot per cell).
struct GpuCell {
    uint  occupantSnakeId;   // 0 = none; 1-based index+1 into snake array
    uint  layerOrderLow, layerOrderHigh;
    uint  segmentCount;
};

// Push constants for a single turn dispatch.
cbuffer TurnParams : register(b0) {
    uint cellCount;
    uint snakeCount;
    uint width, height;
    double night;
    uint randomState;
    uint fruitCount;
    uint vineCount;
    uint eggCount;
    uint fallingDamage;
    uint flashFallLanding;
    uint browserBerryAi;
};

// Outputs: mutated snake states and cell layer deltas, applied serially by the host
// in snake order to preserve ordered mutations (KTD3).
struct GpuSnakeOut {
    uint  id;
    double energy, stress, saturatedFor, assimilation, motion, speed;
    double sprintRemaining;
    double smoothedStress, differentFor;
    double stressColorR, stressColorG, stressColorB;
    double driftColorR, driftColorG, driftColorB;
    double splitHeadOpacity, splitTailOpacity;
    double idleColorSeconds, tailGrowthWait;
    uint  consecutiveMissedMoves;
    double highStressSeconds, recentStressSpike;
    uint  lastFruitTickLow, lastFruitTickHigh;
    uint  lastFruitWasPoisonous;
    uint  moves;
    uint  mood;
    uint  lastMovingGene;
    uint  saving, pendingGrowth;
    uint  exiting, entering;
    uint  reachedParent;
    uint  bodyCount;
    double bodyX[64], bodyY[64];
    int   heading;
};

struct GpuCellOut {
    uint cellIndex;
    uint occupantSnakeId;
    uint layerOrderLow, layerOrderHigh;
    uint segmentCount;
};

// Read-only inputs bound by host.
StructuredBuffer<GpuSnake>   g_snakes   : register(t0);
StructuredBuffer<GpuCell>    g_cells    : register(t1);
StructuredBuffer<double>     g_fieldRaw : register(t2);   // width*height * 3 (R,G,B)
StructuredBuffer<double>     g_fieldPrev: register(t3);
RWStructuredBuffer<GpuSnakeOut>  g_snakeOut : register(u0);
RWStructuredBuffer<GpuCellOut>   g_cellOut  : register(u1);

[numthreads(64, 1, 1)]
void SimTurn(uint3 id : SV_DispatchThreadID) {
    uint s = id.x;
    if (s >= snakeCount) return;

    GpuSnake snake = g_snakes[s];
    GpuSnakeOut out = {};
    out.id = snake.id;

    // ---- Mirror Snake.Advance prologue ----
    double startingCapacity = 0.8 + 0.8 * ZnakeGeneEffective(snake.genes[11], night, snake.genes[4], true); // StressCapacity
    double previousRatio = ZnakeUnit(snake.stress / startingCapacity);
    double tailGrowthWait = snake.tailGrowthWait;
    bool paused = false; // headless has no manual steering in this pass
    if (!ZnakeUnit(snake.stress / startingCapacity) <= ZnakeUnit(ZnakeGeneExpress(snake.genes[16], 0, night, snake.genes[4]) * night)) { // TailGrowthWindow
        tailGrowthWait = 0;
    } else if (!paused) {
        // wait = TailDwell * Between(0.75,1.25) - seconds; seconds folded into per-turn step
        tailGrowthWait = max(0.0, (1.25 + 9.0 * ZnakeGeneEffective(snake.genes[15], night, snake.genes[4], true)) * 1.0 - 0.08); // TailDwell
    }

    ZnakeRng rng = ZnakeRngCreate(randomState);
    double seconds = 0.08; // World.StepSeconds

    // Sprint roll
    double sprintRate = ZnakeGeneExpress(snake.genes[18], night, snake.genes[4], true) * (0.023 + 0.32 * ZnakeGeneExpress(snake.genes[19], night, snake.genes[4], true)); // Sprint * (0.023 + 0.32*SprintFrequency)
    if (snake.sprintRemaining <= 0 && ZnakeRngNext(rng) < 1 - exp(-seconds * sprintRate * (1 - previousRatio))) {
        snake.sprintRemaining = 0.25 + 2.6 * ZnakeGeneExpress(snake.genes[17], night, snake.genes[4], true); // SprintDuration
    }
    double sprintTime = min(snake.sprintRemaining, seconds);
    if (sprintTime > 0) { /* activate Sprint gene */ }
    snake.sprintRemaining -= sprintTime;

    // ---- MoveAndSample movement loop (single motion unit for this pass) ----
    double cruise = min(50.0, 1.15 + 3.6 * ZnakeGeneExpress(snake.genes[14], night, snake.genes[4], true)); // Speed
    double variation = ZnakeRngBetween(rng, -1, 1) * ZnakeGeneExpress(snake.genes[15], night, snake.genes[4], true) * previousRatio; // SpeedVariability
    double target = cruise * max(0.28, 1 + variation) + (sprintTime/seconds) * (2.8 + cruise);
    double acceleration = (0.58 + 2.5 * ZnakeGeneExpress(snake.genes[16], night, snake.genes[4], true)) * (1 + 0.06 * (double)snake.bodyCount + 0.88 * previousRatio); // Acceleration
    snake.speed = min(50.0, (snake.speed < target ? min(snake.speed + acceleration * seconds, target) : max(snake.speed - acceleration * seconds, target)));
    double motion = snake.motion + max(snake.speed, 0) * seconds;

    int chosenHeading = -1;
    bool fell = false;
    int fallDrop = 0, fallHeading = -1;

    if (fallingDamage != 0) {
        // Znake.World.FallHeading port
        Cell head = { (int)snake.bodyX[0], (int)snake.bodyY[0] };
        int launch = 0; // head layer simplified: 0 for this pass
        // (full layer computation needs cell occupancy; deferred to U4b)
        fallHeading = -1;
    }

    int next = (fallHeading >= 0) ? fallHeading : chosenHeading;
    if (next < 0) next = snake.heading;

    Cell head = { (int)snake.bodyX[0], (int)snake.bodyY[0] };
    Cell step = CellDirections[next];
    Cell dest = { head.x + step.x, head.y + step.y };

    // arena bounds
    if (dest.x < 0 || dest.x >= (int)width || dest.y < 0 || dest.y >= (int)height) {
        // no valid move this unit
        chosenHeading = -1;
    } else {
        chosenHeading = next;
    }

    if (chosenHeading >= 0) {
        // insert head
        // shift body
        for (int i = 63; i > 0; --i) { out.bodyX[i] = out.bodyX[i-1]; out.bodyY[i] = out.bodyY[i-1]; }
        out.bodyX[0] = (double)dest.x; out.bodyY[0] = (double)dest.y;
        out.bodyCount = snake.bodyCount;
        out.heading = chosenHeading;

        // drop tail unless growing
        if (snake.pendingGrowth > 0) {
            out.pendingGrowth = snake.pendingGrowth - 1;
        } else {
            if (out.bodyCount > 1) out.bodyCount--;
        }
        out.moves = snake.moves + 1;
    } else {
        out.bodyCount = snake.bodyCount;
        for (int i = 0; i < snake.bodyCount; ++i) { out.bodyX[i] = snake.bodyX[i]; out.bodyY[i] = snake.bodyY[i]; }
        out.heading = snake.heading;
        out.moves = snake.moves;
    }

    // carry through unchanged fields
    out.energy = snake.energy;
    out.stress = snake.stress;
    out.saturatedFor = snake.saturatedFor;
    out.assimilation = snake.assimilation;
    out.motion = motion;
    out.speed = snake.speed;
    out.sprintRemaining = snake.sprintRemaining;
    out.smoothedStress = snake.smoothedStress;
    out.differentFor = snake.differentFor;
    out.stressColorR = snake.stressColorR; out.stressColorG = snake.stressColorG; out.stressColorB = snake.stressColorB;
    out.driftColorR = snake.driftColorR; out.driftColorG = snake.driftColorG; out.driftColorB = snake.driftColorB;
    out.splitHeadOpacity = snake.splitHeadOpacity; out.splitTailOpacity = snake.splitTailOpacity;
    out.idleColorSeconds = snake.idleColorSeconds; out.tailGrowthWait = tailGrowthWait;
    out.consecutiveMissedMoves = snake.consecutiveMissedMoves;
    out.highStressSeconds = snake.highStressSeconds; out.recentStressSpike = snake.recentStressSpike;
    out.lastFruitTickLow = snake.lastFruitTickLow; out.lastFruitTickHigh = snake.lastFruitTickHigh;
    out.lastFruitWasPoisonous = snake.lastFruitWasPoisonous;
    out.mood = snake.mood; out.lastMovingGene = snake.lastMovingGene;
    out.saving = snake.saving; out.pendingGrowth = out.pendingGrowth;
    out.exiting = snake.exiting; out.entering = snake.entering; out.reachedParent = snake.reachedParent;
    out.skinR = snake.skinR; out.skinG = snake.skinG; out.skinB = snake.skinB;
    out.birthColorR = snake.birthColorR; out.birthColorG = snake.birthColorG; out.birthColorB = snake.birthColorB;
    out.mutatedChannels = snake.mutatedChannels;

    g_snakeOut[s] = out;

    // cell output for the head cell
    if (chosenHeading >= 0) {
        uint ci = (uint)(dest.y * width + dest.x);
        GpuCellOut co = {};
        co.cellIndex = ci;
        co.occupantSnakeId = s + 1;
        co.layerOrderLow = 1; co.layerOrderHigh = 0;
        co.segmentCount = 1;
        g_cellOut[s] = co; // one cell output per snake (head)
    }
}
