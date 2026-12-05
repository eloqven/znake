# Concepts

Shared domain vocabulary for this project — entities, named processes, and status concepts with project-specific meaning. Seeded with core domain vocabulary, then accretes as ce-compound and ce-compound-refresh process learnings; direct edits are fine. Glossary only, not a spec or catch-all.

## Simulation core

### Turn
One ordered advance of the world. A turn calls each snake's advance once in list order under a single random stream, applies immediate effects such as fruit, eggs, death and family updates, then advances ecology. A turn covers a fixed simulation-time step, not wall-clock time; the same checkpoint and turn count must reproduce the same world.

### Motion
A per-snake fractional movement budget. Motion accumulates speed multiplied by elapsed simulation time; the snake moves once per whole unit accumulated and carries the remainder into the next turn. Because movement is gated on reaching one, a turn can pass with no move, and a backend that moves every turn is not equivalent.

### Deterministic random stream
A seeded generator whose state is part of the checkpoint. The number, order, and decision mapping of draws are part of behavior; equal final state alone does not prove that the same decisions consumed the same draws in the same order.

### Checkpoint
A validated, portable snapshot of the world, including the random stream state, used to resume a run or seed a parity comparison. A checkpoint is only trustworthy if it round-trips and reproduces subsequent behavior; matching saved fields alone is not parity.
