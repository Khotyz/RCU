using System.Text.Json;
using RedControlUtility.Models;
using RedControlUtility.Services;

namespace RedControlUtility.Linux.Helper;

public sealed class StateStore
{
    private readonly object _gate = new();
    private readonly string _dir;
    private Dictionary<string, TuningSettings> _cards = new();

    public StateStore(string dir)
    {
        _dir = dir;
        Directory.CreateDirectory(dir);
        Load();
    }

    private string StateFile => Path.Combine(_dir, "state.json");
    private string PendingFile => Path.Combine(_dir, "pending");

    private void Load()
    {
        try
        {
            if (File.Exists(StateFile))
            {
                _cards = JsonSerializer.Deserialize<Dictionary<string, TuningSettings>>(File.ReadAllText(StateFile), HelperJson.Options) ?? new();
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"state: {ex.Message}");
            _cards = new();
        }
    }

    public IReadOnlyDictionary<string, TuningSettings> All()
    {
        lock (_gate) return new Dictionary<string, TuningSettings>(_cards);
    }

    public TuningSettings? Get(string card)
    {
        lock (_gate) return _cards.TryGetValue(card, out var t) ? t.Clone() : null;
    }

    public void Set(string card, TuningSettings tuning)
    {
        lock (_gate)
        {
            _cards[card] = tuning.Clone();
            Save();
        }
    }

    public void Forget(string card)
    {
        lock (_gate)
        {
            if (_cards.Remove(card)) Save();
        }
    }

    private void Save()
    {
        try
        {
            AtomicFile.Write(StateFile, JsonSerializer.Serialize(_cards, HelperJson.Options));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"state save: {ex.Message}");
        }
    }

    public bool PendingExists => File.Exists(PendingFile);

    public void MarkPending()
    {
        try
        {
            File.WriteAllText(PendingFile, DateTime.UtcNow.ToString("O"));
        }
        catch
        {
        }
    }

    public void ClearPending()
    {
        try
        {
            if (File.Exists(PendingFile)) File.Delete(PendingFile);
        }
        catch
        {
        }
    }
}
