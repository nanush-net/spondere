namespace Spondere.Engine.Runtime;

// Run lifecycle phases: Idle - no run; Active - run accepting work and joins;
// Completing - in-flight reached zero, terminal event emitting, no joins.
internal enum RunPhase
{
    Idle,
    Active,
    Completing,
}