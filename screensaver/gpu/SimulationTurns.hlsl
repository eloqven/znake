// SimulationTurns.hlsl — ordered per-snake movement turn for the Znake GPU simulation.
// Port of Snake.Advance / MoveAndSample (CPU World.Advance inner loop) to D3D11 compute.
// This increment: steering (ChooseHeading) + movement + fruit consumption.
// SimulationMath.hlsli is prepended by the host before compilation.

struct Cell { int x, y; };
static const Cell CellDirections[4] = { {1,0}, {0,1}, {-1,0}, {0,-1} };

struct GpuFruit {
    uint  id;
    uint  posX, posY;
    double toneR, toneG, toneB;
    double remaining;
    uint  vineId;
    uint  antifruit;          // 1 if antifruit (poisonous to non-matching snakes)
};

struct GpuCell {
    uint  occupantSnakeId;
    uint  layerOrderLow;
    uint  layerOrderHigh;
    uint  segmentCount;
};

struct GpuSnake {
    uint  id;
    uint  resident;
    double genes[45];
    double learned[45];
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
    double highStressSeconds;
    double recentStressSpike;
};

struct GpuSnakeOut {
    uint  id;
    uint  resident;
    double genes[45];
    double learned[45];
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
    uint  ateFruitId;        // 0 = none; 1-based fruit index+1
    uint  ateFruit;          // 1 if this snake ate a fruit this turn
    uint  antifruit;         // 1 if antifruit was consumed this turn
    uint  antifruitPad;      // padding: keep double alignment in C# struct
    double highStressSeconds;
    double recentStressSpike;
};

struct GpuCellOut {
    uint cellIndex;
    uint occupantSnakeId;
    uint layerOrderLow, layerOrderHigh;
    uint segmentCount;
};

struct GpuFruitOut {
    uint  fruitId;
    uint  eaten;             // 1 if consumed this turn
    uint  antifruit;         // 1 if antifruit was consumed
};

// ---- Vine structs ----
// One vine per input entry; square arrays are fixed at MaxVineSquares = 64.
static const uint MaxVineSquares = 64;

struct GpuVine {
    uint  id;
    double genes[45];
    double fruitColorR, fruitColorG, fruitColorB;
    double nextFruitIn;
    uint  squareCount;
    uint  squareX[MaxVineSquares];
    uint  squareY[MaxVineSquares];
    double squareToneR[MaxVineSquares];
    double squareToneG[MaxVineSquares];
    double squareToneB[MaxVineSquares];
    double squareNutrients[MaxVineSquares];
    double squarePeak[MaxVineSquares];
};

struct GpuVineOut {
    uint  id;
    uint  squareCount;
    uint  squareX[MaxVineSquares];
    uint  squareY[MaxVineSquares];
    double squareToneR[MaxVineSquares];
    double squareToneG[MaxVineSquares];
    double squareToneB[MaxVineSquares];
    double squareNutrients[MaxVineSquares];
    double squarePeak[MaxVineSquares];
    double fruitColorR, fruitColorG, fruitColorB;
    double nextFruitIn;
    uint  spawnedFruitId;     // 0 = none; new fruit id from vine
    uint  spawnedFruitX, spawnedFruitY;
    double spawnedFruitToneR, spawnedFruitToneG, spawnedFruitToneB;
    uint  spawnedSnake;       // 1 if empty vine birthed a snake this turn
    uint  spawnedSnakeX, spawnedSnakeY;
    uint  spawnedSnakeHeading;
};

// Buffer bindings (added to the existing register block).
StructuredBuffer<GpuVine>   g_vines    : register(t5);
RWStructuredBuffer<GpuVineOut> g_vineOut : register(u3);

// Antifruit flag on GpuFruit (add antifruit field).
// GpuFruit already has vineId; we add antifruit after it.
// (C# GpuFruitCs must match: id, posX, posY, toneR/G/B, remaining, vineId, antifruit)

cbuffer TurnParams : register(b0) {
    uint cellCount;
    uint snakeCount;
    uint vineCount;
    uint width, height;
    double night;
    double vineShrinkRate;
    uint randomState;
    uint fruitCount;
    uint browserBerryAi;
    uint preferBerryColors;
};

StructuredBuffer<GpuSnake>   g_snakes   : register(t0);
StructuredBuffer<GpuCell>    g_cells    : register(t1);
StructuredBuffer<double>     g_fieldRaw : register(t2);   // width*height*3 (R,G,B per cell)
StructuredBuffer<double>     g_fieldPrev: register(t3);
StructuredBuffer<GpuFruit>   g_fruits   : register(t4);
RWStructuredBuffer<GpuSnakeOut>  g_snakeOut : register(u0);
RWStructuredBuffer<GpuCellOut>   g_cellOut  : register(u1);
RWStructuredBuffer<GpuFruitOut>  g_fruitOut : register(u2);

// Manhattan distance on the grid.
static int GridDist(int x1, int y1, int x2, int y2) {
    return abs(x1 - x2) + abs(y1 - y2);
}

// Oklab-ish distance is too heavy for this increment; use RGB Euclidean distance
// clamped — good enough for steering toward/away from fruit.
static double RgbDist(double r1, double g1, double b1, double r2, double g2, double b2) {
    double dr = r1 - r2, dg = g1 - g2, db = b1 - b2;
    return dr*dr + dg*dg + db*db;
}

// ColorDifference (BrowserBerryAi port): (2*(r+g+b) + min - max) / 6
static double ColorDifference(double r1, double g1, double b1, double r2, double g2, double b2) {
    double r = abs(r1 - r2), g = abs(g1 - g2), b = abs(b1 - b2);
    double nearest = min(r, min(g, b)), farthest = max(r, max(g, b));
    return (2 * (r + g + b) + nearest - farthest) / 6;
}

// AdventureRadius (BrowserBerryAi port): 5 * max(0.2, 1 + Signed(Adventure))
static double AdventureRadius(double adventure) {
    return 5.0 * max(0.2, 1.0 + ZnakeSigned(adventure));
}

// ChooseTarget (BrowserBerryAi port): find the best fruit target for the snake.
// Returns target fruit index (-1 = none) and followingParent flag.
struct ChooseTargetResult {
    int targetFruitIdx;
    uint followingParent;
};

static ChooseTargetResult ChooseTarget(GpuSnake snake, Cell head) {
    ChooseTargetResult result;
    result.targetFruitIdx = -1;
    result.followingParent = 0u;

    double gene = ZnakeSigned(snake.genes[41]); // Gene.FoodSeeking
    if (gene <= -1) return result;

    double best = 1e30;
    int targetIdx = -1;

    for (uint f = 0; f < fruitCount; ++f) {
        GpuFruit fr = g_fruits[f];
        int d = GridDist(head.x, head.y, (int)fr.posX, (int)fr.posY);
        double score = (double)d * (1 - 2 * max(0, gene));
        if (preferBerryColors != 0) {
            score += 2.8 * (2 * ColorDifference(snake.skinR, snake.skinG, snake.skinB,
                fr.toneR, fr.toneG, fr.toneB) - 1);
        }
        if (score >= best) continue;
        best = score;
        targetIdx = (int)f;
    }

    result.targetFruitIdx = targetIdx;
    return result;
}

// ScoreSurroundings (BrowserBerryAi port): collision risk + color field scoring
// for a destination cell against all other snakes.
struct SurroundingsScore {
    double collisionRisk;
    double colorField;
};

static SurroundingsScore ScoreSurroundings(GpuSnake snake, Cell dest, uint selfIndex) {
    SurroundingsScore score;
    score.collisionRisk = 0.0;
    score.colorField = 0.0;

    for (uint o = 0; o < snakeCount; ++o) {
        if (o == selfIndex) continue;
        GpuSnake other = g_snakes[o];
        if (other.bodyCount == 0) continue;

        double difference = ColorDifference(snake.skinR, snake.skinG, snake.skinB,
            other.skinR, other.skinG, other.skinB);
        double risk = 0.01 + 0.99 * difference;
        double attraction = 8 * (1 - 2 * difference);

        // Color field: attraction weighted by inverse distance to other's head.
        int distToHead = GridDist(dest.x, dest.y, (int)other.bodyX[0], (int)other.bodyY[0]);
        score.colorField += attraction / (double)max(1, distToHead);

        // Collision risk: destination overlapping an exposed body segment of another snake.
        for (uint idx = 0; idx < other.bodyCount; ++idx) {
            if (dest.x == (int)other.bodyX[idx] && dest.y == (int)other.bodyY[idx]) {
                // Exposed segment: head or any body segment (parent protection deferred).
                score.collisionRisk = max(score.collisionRisk, risk);
            }
        }
    }

    return score;
}

[numthreads(64, 1, 1)]
void SimTurn(uint3 id : SV_DispatchThreadID) {
    uint s = id.x;
    if (s >= snakeCount) return;

    GpuSnake snake = g_snakes[s];
    GpuSnakeOut o;
    o.id = snake.id;
    o.resident = snake.resident;
    for (uint g = 0; g < 45u; ++g) { o.genes[g] = snake.genes[g]; o.learned[g] = snake.learned[g]; }
    o.bodyCount = snake.bodyCount;
    [unroll]
    for (uint b = 0; b < 64u; ++b) { o.bodyX[b] = snake.bodyX[b]; o.bodyY[b] = snake.bodyY[b]; }
    o.heading = snake.heading;
    o.energy = snake.energy;
    o.stress = snake.stress;
    o.speed = snake.speed;
    o.motion = snake.motion;
    o.sprintRemaining = snake.sprintRemaining;
    o.moves = snake.moves;
    o.pendingGrowth = snake.pendingGrowth;
    o.skinR = snake.skinR; o.skinG = snake.skinG; o.skinB = snake.skinB;
    o.highStressSeconds = snake.highStressSeconds;
    o.recentStressSpike = snake.recentStressSpike;
    o.ateFruitId = 0u;
    o.ateFruit = 0u;
    o.antifruit = 0u;
    o.antifruitPad = 0u;

    ZnakeRng rng = ZnakeRngCreate(randomState + s * 7919u + 1u); // per-snake stream

    Cell head = { (int)snake.bodyX[0], (int)snake.bodyY[0] };
    int heading = (int)snake.heading;
    int opposite = (int)((heading + 2u) % 4u);

    // ---- Stress-jerk steering (TryStressJerk port) ----
    // Chronic stress builds a jerk signal; when it fires, the snake makes a sharp
    // turn (or just refreshes sprint) instead of normal steering.
    int stressJerkHeading = -1;
    double chronic = ZnakeUnit((snake.highStressSeconds - 2.0) / (12.0 - 2.0));
    double signal = 2.0 * chronic + 4.0 * snake.recentStressSpike;
    if (signal > 0.0) {
        double rate = snake.genes[36]; // Gene.StressJerk
        if (rate > 0.0 && ZnakeRngNext(rng) < ZnakeUnit(rate * signal)) {
            if (snake.sprintRemaining > 0.0 || ZnakeRngNext(rng) >= 0.5) {
                int firstTurn = ZnakeRngNext(rng) < 0.5 ? -1 : 1;
                for (int choice = 0; choice < 2; choice++) {
                    int turn = choice == 0 ? firstTurn : -firstTurn;
                    int hj = (int)(((uint)(heading + turn + 4)) % 4u);
                    Cell dj = CellDirections[hj];
                    Cell dc = { head.x + dj.x, head.y + dj.y };
                    if (dc.x >= 0 && dc.x < (int)width && dc.y >= 0 && dc.y < (int)height) {
                        uint dci = (uint)(dc.y * (int)width + dc.x);
                        GpuCell dcell = g_cells[dci];
                        if (dcell.segmentCount == 0u) {
                            stressJerkHeading = hj;
                            break;
                        }
                    }
                }
            }
            if (stressJerkHeading < 0 && snake.sprintRemaining <= 0.0) {
                snake.sprintRemaining = 0.25 + 2.6 * ZnakeGeneExpress(snake.genes[19], night, snake.genes[4], true);
            }
        }
    }

    // ---- Steering (ChooseHeading port) ----
    int browserBerryTargetIdx = -1;
    uint browserBerryFollowingParent = 0u;
    if (browserBerryAi != 0) {
        ChooseTargetResult ct = ChooseTarget(snake, head);
        browserBerryTargetIdx = ct.targetFruitIdx;
        browserBerryFollowingParent = ct.followingParent;
    } else {
        // Nearest fruit within vision radius (normal steering).
        double visionRadius = snake.genes[37]; // Gene.VisionRadius
        int bestFruitDist = 2147483647;
        for (uint f = 0; f < fruitCount; ++f) {
            GpuFruit fr = g_fruits[f];
            int d = GridDist(head.x, head.y, (int)fr.posX, (int)fr.posY);
            if (d <= (int)visionRadius && d < bestFruitDist) {
                bestFruitDist = d;
                browserBerryTargetIdx = (int)f;
            }
        }
    }
    bool sawFruit = (browserBerryTargetIdx >= 0);
    if (sawFruit) {
        // activate VisionRadius gene (carried; no side effect needed here)
    }

    int selected = -1;
    double bestScore = -3.402823466e+38F; // -FLT_MAX
    double bestWithoutFlicker = bestScore;
    int withoutFlicker = -1;
    bool hasFreeDirection = false;

    for (int candidate = 0; candidate < 4; ++candidate) {
        if (candidate == opposite) continue;
        Cell next = CellDirections[candidate];
        Cell dest = { head.x + next.x, head.y + next.y };
        bool inside = (dest.x >= 0 && dest.x < (int)width && dest.y >= 0 && dest.y < (int)height);
        if (!inside) continue;

        // Occupancy: cell already has a segment -> skip (ordered resolution deferred to host).
        uint ci = (uint)(dest.y * (int)width + dest.x);
        GpuCell cell = g_cells[ci];
        bool occupied = (cell.segmentCount > 0u);
        if (occupied) continue;

        double jitter = ZnakeRngBetween(rng, -0.14, 0.14);

        // Color distance to destination cell.
        double color = 0.46;
        int idx = (dest.y * (int)width + dest.x) * 3;
        if (idx >= 0 && idx + 2 < (int)(cellCount * 3)) {
            double fr = g_fieldRaw[idx];
            double fg = g_fieldRaw[idx + 1];
            double fb = g_fieldRaw[idx + 2];
            color = RgbDist(snake.skinR, snake.skinG, snake.skinB, fr, fg, fb);
        }
        double baseScore = -color + (candidate == heading ? 0.07 : 0.0) + jitter;

        if (browserBerryAi != 0 && browserBerryTargetIdx >= 0) {
            // Browser Berry AI: steer toward the chosen target fruit.
            GpuFruit fr = g_fruits[(uint)browserBerryTargetIdx];
            int distToTarget = GridDist(dest.x, dest.y, (int)fr.posX, (int)fr.posY);
            baseScore -= 13.0 * (double)distToTarget;
        } else if (sawFruit) {
            GpuFruit fr = g_fruits[(uint)browserBerryTargetIdx];
            baseScore += 13.0 * ((double)GridDist(head.x, head.y, (int)fr.posX, (int)fr.posY)
                                - (double)GridDist(dest.x, dest.y, (int)fr.posX, (int)fr.posY));
        }

        // Jump / layer penalty (landing layer 0 -> no penalty in this increment).
        double jumpHeight = 0.0;
        baseScore -= 4.0 + 2.0 * jumpHeight;

        if (!occupied) hasFreeDirection = true;

        if (browserBerryAi != 0) {
            SurroundingsScore ss = ScoreSurroundings(snake, dest, s);
            baseScore -= 80.0 * ss.collisionRisk;
            baseScore += 2.2 * ss.colorField;
        }

        double flicker = 0.0; // field flicker deferred (needs previous frame)
        double score = baseScore + flicker;

        if (baseScore > bestWithoutFlicker) { bestWithoutFlicker = baseScore; withoutFlicker = candidate; }
        if (score > bestScore) { bestScore = score; selected = candidate; }
    }

    // canReverse (MovementDrive) + !hasFreeDirection -> reverse.
    bool canReverse = false; // MovementDrive gene gating deferred
    if (canReverse && !hasFreeDirection) {
        Cell rear = { head.x + CellDirections[opposite].x, head.y + CellDirections[opposite].y };
        bool rearInside = (rear.x >= 0 && rear.x < (int)width && rear.y >= 0 && rear.y < (int)height);
        bool rearOccupied = false;
        if (rearInside) {
            uint rci = (uint)(rear.y * width + rear.x);
            GpuCell rcell = g_cells[rci];
            rearOccupied = (rcell.segmentCount > 0u);
        }
        if (rearInside && !rearOccupied) {
            selected = opposite;
        }
    }

    // ---- Movement ----
    int nextHeading;
    if (stressJerkHeading >= 0) {
        nextHeading = stressJerkHeading;
    } else {
        nextHeading = (selected >= 0) ? selected : heading;
    }
    Cell step = CellDirections[nextHeading];
    Cell dest = { head.x + step.x, head.y + step.y };
    bool ok = (dest.x >= 0 && dest.x < (int)width && dest.y >= 0 && dest.y < (int)height);

    o.heading = (uint)nextHeading;
    o.moves = snake.moves + 1u;

    if (ok) {
        // insert head, shift body — tail is dropped by the shift overwriting it;
        // bodyCount stays the same (CPU parity: move preserves length unless growing).
        [unroll]
        for (int b = 63; b > 0; --b) { o.bodyX[b] = o.bodyX[b - 1]; o.bodyY[b] = o.bodyY[b - 1]; }
        o.bodyX[0] = (uint)dest.x; o.bodyY[0] = (uint)dest.y;
        if (o.pendingGrowth > 0u) {
            o.pendingGrowth--; // consume one growth unit; snake grows by 1 this turn
        } else {
            o.pendingGrowth = 0u;
        }

        // Fruit consumption at head cell.
        o.ateFruitId = 0u;
        o.ateFruit = 0u;
        if (browserBerryTargetIdx >= 0) {
            GpuFruit fr = g_fruits[(uint)browserBerryTargetIdx];
            if (dest.x == (int)fr.posX && dest.y == (int)fr.posY) {
                // head landed on the target fruit cell
                o.ateFruitId = (uint)(browserBerryTargetIdx + 1u); // 1-based index+1
                o.ateFruit = 1u;
                o.energy += 1.0; // placeholder energy award; full port later
                if (fr.antifruit != 0u) o.antifruit = 1u; // mark antifruit consumed
            }
        }
    } else {
        // no valid move: keep body, advance moves only
        [unroll]
        for (int b = 0; b < (int)snake.bodyCount && b < 64; ++b) { o.bodyX[b] = snake.bodyX[b]; o.bodyY[b] = snake.bodyY[b]; }
        o.bodyCount = snake.bodyCount;
        o.ateFruitId = 0u; o.ateFruit = 0u;
    }

    o.sprintRemaining = snake.sprintRemaining;

    g_snakeOut[s] = o;

    // Cell output for the head cell.
    if (ok) {
        GpuCellOut co;
        co.cellIndex = (uint)(dest.y * (int)width + dest.x);
        co.occupantSnakeId = s + 1u;
        co.layerOrderLow = 1u; co.layerOrderHigh = 0u;
        co.segmentCount = 1u;
        g_cellOut[s] = co;
    }

    // Fruit output: mark consumed fruit.
    if (o.ateFruit != 0u && o.ateFruitId != 0u) {
        GpuFruitOut fo;
        fo.fruitId = o.ateFruitId - 1u; // back to 0-based
        fo.eaten = 1u;
        fo.antifruit = o.antifruit;
        g_fruitOut[s] = fo;
    } else {
        GpuFruitOut fo;
        fo.fruitId = 0u; fo.eaten = 0u; fo.antifruit = 0u;
        g_fruitOut[s] = fo;
    }
}

// ---- Vine decay (CPU Ecology.Advance vine port) ----
// Runs one thread per vine (s >= snakeCount in combined dispatch).
// Decays square nutrients, removes empty squares, spawns fruit/snake.

static double VineDecayRate(double genes45, double night, uint fruitCountForVine) {
    // Gene.ColorDrift = index 10 (from CPU Genome), Gene.StressCapacity = index 43
    double colorDrift = ZnakeSigned(genes45); // caller passes gene value directly
    double rate = 0.005 + 0.024 * colorDrift;
    double protection = (fruitCountForVine >= 2) ? (1.45 + 3.6 * ZnakeSigned(genes45)) : 1.0;
    return rate / protection;
}

static double FruitNutrients = 1.0;
static double MinimumSquareNutrients = 0.00005;
static double VineDeathSnakeChance = 1.0 / 987.0;

[numthreads(64, 1, 1)]
void SimVineDecay(uint3 id : SV_DispatchThreadID) {
    uint v = id.x;
    if (v >= vineCount) return;

    GpuVine vine = g_vines[v];
    GpuVineOut o;
    o.id = vine.id;
    o.squareCount = vine.squareCount;
    for (uint sq = 0; sq < MaxVineSquares; ++sq) {
        o.squareX[sq] = vine.squareX[sq];
        o.squareY[sq] = vine.squareY[sq];
        o.squareToneR[sq] = vine.squareToneR[sq];
        o.squareToneG[sq] = vine.squareToneG[sq];
        o.squareToneB[sq] = vine.squareToneB[sq];
        o.squareNutrients[sq] = vine.squareNutrients[sq];
        o.squarePeak[sq] = vine.squarePeak[sq];
    }
    o.fruitColorR = vine.fruitColorR;
    o.fruitColorG = vine.fruitColorG;
    o.fruitColorB = vine.fruitColorB;
    o.nextFruitIn = vine.nextFruitIn;
    o.spawnedFruitId = 0u;
    o.spawnedFruitX = 0u; o.spawnedFruitY = 0u;
    o.spawnedFruitToneR = 0; o.spawnedFruitToneG = 0; o.spawnedFruitToneB = 0;
    o.spawnedSnake = 0u;
    o.spawnedSnakeX = 0u; o.spawnedSnakeY = 0u; o.spawnedSnakeHeading = 0u;

    // Decay rate (simplified: no per-vine fruit count on GPU yet).
    double decay = VineDecayRate(vine.genes[10], night, 0u) * 1.0 * vineShrinkRate;
    // Note: seconds folded into vineShrinkRate by the host.

    // Track removed squares (last 2 for snake birth).
    uint lastSquare1X = 0u, lastSquare1Y = 0u;
    uint lastSquare2X = 0u, lastSquare2Y = 0u;
    bool hasLast1 = false, hasLast2 = false;

    // Decay each square.
    uint writeIdx = 0;
    for (uint dq = 0; dq < vine.squareCount; ++dq) {
        double nutrients = o.squareNutrients[dq] - o.squarePeak[dq] * decay;
        if (nutrients <= MinimumSquareNutrients) {
            // Square removed - remember last 2 positions.
            if (hasLast1) { lastSquare2X = lastSquare1X; lastSquare2Y = lastSquare1Y; hasLast2 = true; }
            lastSquare1X = o.squareX[dq]; lastSquare1Y = o.squareY[dq]; hasLast1 = true;
        } else {
            // Keep square with updated nutrients.
            o.squareX[writeIdx] = o.squareX[dq];
            o.squareY[writeIdx] = o.squareY[dq];
            o.squareToneR[writeIdx] = o.squareToneR[dq];
            o.squareToneG[writeIdx] = o.squareToneG[dq];
            o.squareToneB[writeIdx] = o.squareToneB[dq];
            o.squareNutrients[writeIdx] = nutrients;
            o.squarePeak[writeIdx] = o.squarePeak[dq];
            writeIdx++;
        }
    }
    o.squareCount = writeIdx;

    // Empty vine: 1-in-987 chance to spawn a snake from last 2 squares.
    if (o.squareCount == 0 && hasLast1 && hasLast2) {
        ZnakeRng rng = ZnakeRngCreate(randomState + vineCount * 7919u + v + 1u);
        if (ZnakeRngNext(rng) < VineDeathSnakeChance) {
            o.spawnedSnake = 1u;
            o.spawnedSnakeX = lastSquare1X;
            o.spawnedSnakeY = lastSquare1Y;
            // Heading from square1 -> square2 direction.
            int dx = (int)lastSquare2X - (int)lastSquare1X;
            int dy = (int)lastSquare2Y - (int)lastSquare1Y;
            uint heading = 0u;
            if (dx == 1 && dy == 0) heading = 0u;
            else if (dx == 0 && dy == 1) heading = 1u;
            else if (dx == -1 && dy == 0) heading = 2u;
            else if (dx == 0 && dy == -1) heading = 3u;
            o.spawnedSnakeHeading = heading;
        }
    }

    // Fruit spawning.
    if (o.squareCount > 0) {
        o.nextFruitIn -= 1.0; // one step
        if (o.nextFruitIn <= 0.0) {
            double capacity = ZnakeSigned(vine.genes[43]); // Gene.StressCapacity
            o.nextFruitIn = 2.0 + 4.0 * (1.0 - ZnakeUnit(capacity));
            double stock = 0.0;
            for (uint tq = 0; tq < o.squareCount; ++tq) stock += o.squareNutrients[tq];
            if (stock >= FruitNutrients) {
                // Spawn fruit at first square position.
                o.spawnedFruitId = vine.id; // temp id, host assigns real id
                o.spawnedFruitX = o.squareX[0];
                o.spawnedFruitY = o.squareY[0];
                o.spawnedFruitToneR = o.fruitColorR;
                o.spawnedFruitToneG = o.fruitColorG;
                o.spawnedFruitToneB = o.fruitColorB;
                // Reduce square nutrients.
                double remaining = (stock - FruitNutrients) / stock;
                for (uint rq = 0; rq < o.squareCount; ++rq) {
                    o.squareNutrients[rq] *= remaining;
                    if (o.squareNutrients[rq] <= MinimumSquareNutrients) {
                        // Square consumed - remove by not copying (handled by compaction below).
                    }
                }
                // Recompact squares after fruit consumption.
                uint writeIdx2 = 0;
                for (uint cq = 0; cq < o.squareCount; ++cq) {
                    if (o.squareNutrients[cq] > MinimumSquareNutrients) {
                        o.squareX[writeIdx2] = o.squareX[cq];
                        o.squareY[writeIdx2] = o.squareY[cq];
                        o.squareToneR[writeIdx2] = o.squareToneR[cq];
                        o.squareToneG[writeIdx2] = o.squareToneG[cq];
                        o.squareToneB[writeIdx2] = o.squareToneB[cq];
                        o.squareNutrients[writeIdx2] = o.squareNutrients[cq];
                        o.squarePeak[writeIdx2] = o.squarePeak[cq];
                        writeIdx2++;
                    }
                }
                o.squareCount = writeIdx2;
            }
        }
    }

    g_vineOut[v] = o;
}
