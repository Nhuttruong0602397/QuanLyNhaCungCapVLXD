using System.Text;
using Microsoft.EntityFrameworkCore;
using QuanLyNhaCungCapVLXD.Models;

namespace QuanLyNhaCungCapVLXD.Data;

/// <summary>Repairs legacy UTF-8 text that was decoded as Windows-1252 before it reached SQL.</summary>
public static class LegacyTextRepair
{
    private static readonly Dictionary<char, byte> Cp1252 = new()
    {
        ['€']=0x80,['‚']=0x82,['ƒ']=0x83,['„']=0x84,['…']=0x85,['†']=0x86,['‡']=0x87,['ˆ']=0x88,['‰']=0x89,
        ['Š']=0x8a,['‹']=0x8b,['Œ']=0x8c,['Ž']=0x8e,['‘']=0x91,['’']=0x92,['“']=0x93,['”']=0x94,['•']=0x95,
        ['–']=0x96,['—']=0x97,['˜']=0x98,['™']=0x99,['š']=0x9a,['›']=0x9b,['œ']=0x9c,['ž']=0x9e,['Ÿ']=0x9f
    };

    public static async Task RepairDatabaseAsync(AppDbContext db)
    {
        var rows = new List<object>();
        rows.AddRange((await db.Suppliers.ToListAsync()).Cast<object>());
        rows.AddRange((await db.Materials.ToListAsync()).Cast<object>());
        rows.AddRange((await db.MaterialGroups.ToListAsync()).Cast<object>());
        rows.AddRange((await db.PurchaseOrders.ToListAsync()).Cast<object>());
        rows.AddRange((await db.PurchaseOrderLines.ToListAsync()).Cast<object>());
        rows.AddRange((await db.Users.ToListAsync()).Cast<object>());
        rows.AddRange((await db.QualityInspections.ToListAsync()).Cast<object>());
        rows.AddRange((await db.SupplierContracts.ToListAsync()).Cast<object>());
        rows.AddRange((await db.ContractChangeLogs.ToListAsync()).Cast<object>());
        rows.AddRange((await db.PurchaseRequests.ToListAsync()).Cast<object>());
        rows.AddRange((await db.EvaluationCriteria.ToListAsync()).Cast<object>());
        rows.AddRange((await db.SupplierEvaluationSnapshots.ToListAsync()).Cast<object>());
        rows.AddRange((await db.SystemNotifications.ToListAsync()).Cast<object>());
        rows.AddRange((await db.UserActivityLogs.ToListAsync()).Cast<object>());

        foreach (var row in rows.Distinct())
        foreach (var property in db.Entry(row).Properties.Where(p => p.Metadata.ClrType == typeof(string)))
            if (property.CurrentValue is string value)
            {
                var repaired = Repair(value);
                if (!string.Equals(value, repaired, StringComparison.Ordinal)) property.CurrentValue = repaired;
            }
        if (db.ChangeTracker.HasChanges()) await db.SaveChangesAsync();
    }

    public static string Repair(string value)
    {
        var current = value;
        for (var pass = 0; pass < 3; pass++)
        {
            var score = MarkerScore(current);
            if (score == 0) break;
            var bytes = new List<byte>(current.Length);
            var supported = true;
            foreach (var ch in current)
            {
                if (ch <= 0xff) bytes.Add((byte)ch);
                else if (Cp1252.TryGetValue(ch, out var mapped)) bytes.Add(mapped);
                else { supported = false; break; }
            }
            if (!supported) break;
            string candidate;
            try { candidate = new UTF8Encoding(false, true).GetString(bytes.ToArray()); }
            catch (DecoderFallbackException) { break; }
            if (MarkerScore(candidate) >= score) break;
            current = candidate;
        }
        return current;
    }

    private static int MarkerScore(string value)
    {
        var score = 0;
        foreach (var ch in value) if (ch is 'Ã' or 'Ä' or 'Å' or 'Â') score += 2;
        for (var i = 0; i + 1 < value.Length; i++)
        {
            if (value[i] == 'á' && value[i + 1] is 'º' or '»') score += 2;
            if (value[i] == 'â' && value[i + 1] is '€' or '†' or '‡') score += 2;
        }
        return score;
    }
}
