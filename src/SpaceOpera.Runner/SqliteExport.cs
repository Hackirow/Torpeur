namespace SpaceOpera.Runner;

using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SpaceOpera.Core.Battle;
using SpaceOpera.Core.Journal;

/// <summary>
/// Export d'un lot de duels dans SQLite (spécification, section des résultats) : tables battles, events,
/// snapshots (état vrai de chaque vaisseau à chaque impulse) et contacts (perception de chaque camp).
/// battles est toujours remplie ; les trois autres seulement en mode complet, car elles pèsent lourd.
/// </summary>
public sealed class SqliteExport : IDisposable
{
    private readonly SqliteConnection _db;
    private readonly SqliteTransaction _tx;
    private readonly bool _full;

    public SqliteExport(string path, bool full)
    {
        _full = full;
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path }.ToString());
        _db.Open();
        Exec("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS battles (
                id INTEGER PRIMARY KEY, batch TEXT NOT NULL, scenario TEXT NOT NULL, seed INTEGER NOT NULL,
                sides TEXT NOT NULL, winner INTEGER, reason TEXT NOT NULL, impulses INTEGER NOT NULL,
                points_lost TEXT NOT NULL, fingerprint TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS events (
                battle INTEGER NOT NULL, id INTEGER NOT NULL, impulse INTEGER NOT NULL, phase TEXT NOT NULL,
                type TEXT NOT NULL, source INTEGER NOT NULL, target INTEGER NOT NULL, cause INTEGER, data TEXT NOT NULL,
                PRIMARY KEY (battle, id));
            CREATE TABLE IF NOT EXISTS snapshots (
                battle INTEGER NOT NULL, impulse INTEGER NOT NULL, ship INTEGER NOT NULL, state TEXT NOT NULL,
                PRIMARY KEY (battle, impulse, ship));
            CREATE TABLE IF NOT EXISTS contacts (
                battle INTEGER NOT NULL, impulse INTEGER NOT NULL, side INTEGER NOT NULL, track INTEGER NOT NULL,
                level TEXT NOT NULL, x REAL NOT NULL, y REAL NOT NULL,
                PRIMARY KEY (battle, impulse, side, track));
            """);
        _tx = _db.BeginTransaction();
    }

    /// <summary>Insère la ligne de la bataille et renvoie son identifiant, à passer aux autres tables.</summary>
    public long AddBattle(string batch, string scenario, ulong seed, string sidesJson, BattleOutcome outcome,
        BattleState final, BattleJournal journal)
    {
        var lost = final.Ships.GroupBy(s => s.Side.Value).OrderBy(g => g.Key).ToDictionary(
            g => g.Key.ToString(CultureInfo.InvariantCulture),
            g => g.Where(s => s.Status is ShipStatus.Destroyed or ShipStatus.Wreck).Sum(s => s.Points));
        using var cmd = Command("""
            INSERT INTO battles (batch, scenario, seed, sides, winner, reason, impulses, points_lost, fingerprint)
            VALUES ($batch, $scenario, $seed, $sides, $winner, $reason, $impulses, $lost, $fp);
            SELECT last_insert_rowid();
            """);
        cmd.Parameters.AddWithValue("$batch", batch);
        cmd.Parameters.AddWithValue("$scenario", scenario);
        cmd.Parameters.AddWithValue("$seed", (long)seed);
        cmd.Parameters.AddWithValue("$sides", sidesJson);
        cmd.Parameters.AddWithValue("$winner", outcome.Winner is { } w ? w.Value : DBNull.Value);
        cmd.Parameters.AddWithValue("$reason", outcome.Reason);
        cmd.Parameters.AddWithValue("$impulses", final.Impulse);
        cmd.Parameters.AddWithValue("$lost", JsonSerializer.Serialize(lost));
        cmd.Parameters.AddWithValue("$fp", journal.Fingerprint());
        long id = (long)cmd.ExecuteScalar()!;
        if (_full) AddEvents(id, journal);
        return id;
    }

    /// <summary>État vrai et perception d'une impulse (mode complet seulement).</summary>
    public void AddImpulse(long battle, BattleState state)
    {
        if (!_full) return;
        using var snap = Command("INSERT INTO snapshots (battle, impulse, ship, state) VALUES ($b, $r, $s, $state)");
        foreach (var ship in state.Ships.OrderBy(s => s.Id.Value))
        {
            snap.Parameters.Clear();
            snap.Parameters.AddWithValue("$b", battle);
            snap.Parameters.AddWithValue("$r", state.Impulse);
            snap.Parameters.AddWithValue("$s", ship.Id.Value);
            snap.Parameters.AddWithValue("$state", JsonSerializer.Serialize(new
            {
                status = ship.Status.ToString(), x = ship.Position.X, y = ship.Position.Y,
                vx = ship.Velocity.X, vy = ship.Velocity.Y, heading = ship.Heading,
                shieldPort = ship.ShieldPort, shieldStarboard = ship.ShieldStarboard, shieldBow = ship.ShieldBow, shieldStern = ship.ShieldStern,
                destroyedCells = ship.DestroyedCells.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value),
                energyProduced = ship.EnergyProduced, energySpent = ship.EnergySpent,
            }));
            snap.ExecuteNonQuery();
        }
        using var contact = Command("INSERT INTO contacts (battle, impulse, side, track, level, x, y) VALUES ($b, $r, $side, $t, $l, $x, $y)");
        foreach (var (side, table) in state.Contacts.OrderBy(kv => kv.Key.Value))
            foreach (var c in table.Tracks)
            {
                contact.Parameters.Clear();
                contact.Parameters.AddWithValue("$b", battle);
                contact.Parameters.AddWithValue("$r", state.Impulse);
                contact.Parameters.AddWithValue("$side", side.Value);
                contact.Parameters.AddWithValue("$t", c.TrackId);
                contact.Parameters.AddWithValue("$l", c.Level.ToString());
                contact.Parameters.AddWithValue("$x", c.LastPosition.X);
                contact.Parameters.AddWithValue("$y", c.LastPosition.Y);
                contact.ExecuteNonQuery();
            }
    }

    private void AddEvents(long battle, BattleJournal journal)
    {
        using var cmd = Command("""
            INSERT INTO events (battle, id, impulse, phase, type, source, target, cause, data)
            VALUES ($b, $id, $r, $p, $t, $s, $tg, $c, $d)
            """);
        foreach (var e in journal.Events)
        {
            cmd.Parameters.Clear();
            cmd.Parameters.AddWithValue("$b", battle);
            cmd.Parameters.AddWithValue("$id", e.Id.Value);
            cmd.Parameters.AddWithValue("$r", e.Impulse);
            cmd.Parameters.AddWithValue("$p", e.Phase);
            cmd.Parameters.AddWithValue("$t", e.Type);
            cmd.Parameters.AddWithValue("$s", e.Source);
            cmd.Parameters.AddWithValue("$tg", e.Target);
            cmd.Parameters.AddWithValue("$c", e.Cause is { } c ? c.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$d", JsonSerializer.Serialize(e.Values));
            cmd.ExecuteNonQuery();
        }
    }

    private SqliteCommand Command(string sql)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.Transaction = _tx;
        return cmd;
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        _tx.Commit();
        _tx.Dispose();
        _db.Dispose();
    }
}
