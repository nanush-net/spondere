namespace Spondere.Abstractions.Types;

// D-CS-040: two pool types. Local: user-owned, per-device.
// Server: admin-curated, governance machinery applies.
public enum PoolType
{
    Local,
    Server
}
