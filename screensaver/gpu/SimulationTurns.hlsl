// SimulationTurns.hlsl — ordered per-snake movement turn for the Znake GPU simulation.
// Port of Snake.Advance / MoveAndSample (CPU World.Advance inner loop) to D3D11 compute.
// SimulationMath.hlsli is prepended by the host before compilation.

struct Cell { int x, y; };
static const Cell CellDirections[4] = { {1,0}, {0,1}, {-1,0}, {0,-1} };

struct GpuSnake {
    uint  id;
    uint  resident;
    uint  genes[42];
    uint  bodyCount;
    uint  bodyX[64];
    uint  bodyY[64];
    uint  heading;
    double energy;
    double stress;
    double speed;
    double motion;
    double sprintRemaining;
    uint  moves;
    uint  pendingGrowth;
    double skinR, skinG, skinB;
};

cbuffer TurnParams : register(b0) {
    uint cellCount;
    uint snakeCount;
    uint width, height;
    double night;
    uint randomState;
};

StructuredBuffer<GpuSnake>   g_snakes   : register(t0);
RWStructuredBuffer<GpuSnake> g_snakeOut : register(u0);

[numthreads(64, 1, 1)]
void SimTurn(uint3 id : SV_DispatchThreadID) {
    uint s = id.x;
    if (s >= snakeCount) return;

    GpuSnake snake = g_snakes[s];
    GpuSnake o;
    o.id = snake.id;
    o.resident = snake.resident;
    for (uint g = 0; g < 42u; ++g) o.genes[g] = snake.genes[g];
    o.bodyCount = snake.bodyCount;
    for (uint b = 0; b < 64u; ++b) { o.bodyX[b] = snake.bodyX[b]; o.bodyY[b] = snake.bodyY[b]; }
    o.heading = snake.heading;
    o.energy = snake.energy;
    o.stress = snake.stress;
    o.speed = snake.speed;
    o.motion = snake.motion;
    o.sprintRemaining = snake.sprintRemaining;
    o.moves = snake.moves + 1u;
    o.pendingGrowth = snake.pendingGrowth;
    o.skinR = snake.skinR; o.skinG = snake.skinG; o.skinB = snake.skinB;

    // One motion unit of ordered movement (head insert, tail drop).
    Cell head = { (int)snake.bodyX[0], (int)snake.bodyY[0] };
    int next = (int)snake.heading;
    Cell dest = { head.x + CellDirections[next].x, head.y + CellDirections[next].y };
    bool ok = (dest.x >= 0 && dest.x < (int)width && dest.y >= 0 && dest.y < (int)height);

    if (ok && o.pendingGrowth == 0u && o.bodyCount > 1u) {
        o.bodyCount--;
    }

    g_snakeOut[s] = o;
}
