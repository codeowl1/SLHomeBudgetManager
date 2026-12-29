namespace SLHomeBudgetManager.Models;

public sealed class BudgetArchive
{
    public const int MinYear = 1900;
    public const int MaxYear = 2200;

    private readonly Dictionary<int, BudgetSnapshot> _years;

    public BudgetArchive(int activeYear, IReadOnlyDictionary<int, BudgetSnapshot> years)
    {
        _years = new Dictionary<int, BudgetSnapshot>();
        foreach (var pair in years)
        {
            if (!IsValidYear(pair.Key) || pair.Value is null)
            {
                continue;
            }

            _years[pair.Key] = pair.Value;
        }

        if (_years.Count == 0)
        {
            throw new ArgumentException("A budget archive needs at least one yearly snapshot.", nameof(years));
        }

        ActiveYear = _years.ContainsKey(activeYear) ? activeYear : FirstYear();
        UpdatedAt = BudgetTimestamps.Migrated;
        Tombstones = [];
    }

    public int ActiveYear { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public List<BudgetTombstone> Tombstones { get; }

    public BudgetSnapshot ActiveSnapshot => _years[ActiveYear];

    public int YearCount => _years.Count;

    public bool CanDeleteYear => _years.Count > 1;

    public int HighestYear
    {
        get
        {
            var highest = int.MinValue;
            foreach (var year in _years.Keys)
            {
                if (year > highest)
                {
                    highest = year;
                }
            }

            return highest;
        }
    }

    public static int CurrentCalendarYear
    {
        get
        {
            var year = DateTime.Now.Year;
            if (year < MinYear)
            {
                return MinYear;
            }

            return year > MaxYear ? MaxYear : year;
        }
    }

    public static bool IsValidYear(int year) => year >= MinYear && year <= MaxYear;

    public static BudgetArchive FromSingleYear(BudgetSnapshot snapshot, int year)
    {
        var resolvedYear = IsValidYear(year) ? year : CurrentCalendarYear;
        return new BudgetArchive(resolvedYear, new Dictionary<int, BudgetSnapshot> { [resolvedYear] = snapshot });
    }

    public IReadOnlyList<int> GetYears()
    {
        var years = new List<int>(_years.Count);
        foreach (var year in _years.Keys)
        {
            years.Add(year);
        }

        years.Sort();
        return years;
    }

    public BudgetSnapshot? GetYear(int year)
        => _years.TryGetValue(year, out var snapshot) ? snapshot : null;

    public bool ContainsYear(int year) => _years.ContainsKey(year);

    public void ReplaceYears(int activeYear, IReadOnlyDictionary<int, BudgetSnapshot> years)
    {
        _years.Clear();
        foreach (var pair in years)
        {
            if (!IsValidYear(pair.Key) || pair.Value is null)
            {
                continue;
            }

            _years[pair.Key] = pair.Value;
        }

        if (_years.Count == 0)
        {
            throw new ArgumentException("A budget archive needs at least one yearly snapshot.", nameof(years));
        }

        ActiveYear = _years.ContainsKey(activeYear) ? activeYear : FirstYear();
    }

    public bool TrySetActiveYear(int year)
    {
        if (!_years.ContainsKey(year))
        {
            return false;
        }

        ActiveYear = year;
        Touch();
        return true;
    }

    public void SetUpdatedAt(DateTimeOffset updatedAt) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt);

    public void Touch(DateTimeOffset? updatedAt = null) => UpdatedAt = BudgetTimestamps.Normalize(updatedAt ?? BudgetTimestamps.UtcNow);

    public void ReplaceTombstones(IReadOnlyList<BudgetTombstone> tombstones)
    {
        Tombstones.Clear();
        for (var i = 0; i < tombstones.Count; i++)
        {
            Tombstones.Add(tombstones[i]);
        }
    }

    public void AddTombstone(BudgetTombstone tombstone)
    {
        for (var i = 0; i < Tombstones.Count; i++)
        {
            var existing = Tombstones[i];
            if (string.Equals(existing.Kind, tombstone.Kind, StringComparison.Ordinal)
                && string.Equals(existing.Id, tombstone.Id, StringComparison.Ordinal)
                && existing.Year == tombstone.Year
                && string.Equals(existing.CategoryId, tombstone.CategoryId, StringComparison.Ordinal))
            {
                if (tombstone.DeletedAt > existing.DeletedAt)
                {
                    Tombstones[i] = tombstone;
                }

                return;
            }
        }

        Tombstones.Add(tombstone);
    }

    public bool TryCreateYear(int year, bool cloneFromActive)
    {
        if (!IsValidYear(year) || _years.ContainsKey(year))
        {
            return false;
        }

        var source = ActiveSnapshot;
        _years[year] = cloneFromActive ? source.Clone() : source.CloneBlank();
        _years[year].Touch();
        ActiveYear = year;
        Touch();
        return true;
    }

    public bool TryDeleteYear(int year)
    {
        if (_years.Count <= 1 || !_years.ContainsKey(year))
        {
            return false;
        }

        _years.Remove(year);
        AddTombstone(BudgetTombstone.ForYear(year, BudgetTimestamps.UtcNow));
        if (ActiveYear == year)
        {
            ActiveYear = NearestRemainingYear(year);
        }

        Touch();
        return true;
    }

    private int FirstYear()
    {
        var years = GetYears();
        return years[0];
    }

    private int NearestRemainingYear(int removedYear)
    {
        var years = GetYears();
        var candidate = years[0];
        for (var i = 0; i < years.Count; i++)
        {
            if (years[i] < removedYear)
            {
                candidate = years[i];
            }
        }

        if (candidate < removedYear)
        {
            return candidate;
        }

        return years[0];
    }
}
