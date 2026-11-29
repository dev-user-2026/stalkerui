using System.Collections.ObjectModel;

namespace StalkerUI;

/// <summary>Liste mit gleitendem Sichtfenster: Tastatur bewegt die Auswahl, Mausrad scrollt das Fenster.</summary>
public sealed class Pager : ViewModelBase
{
    int _size;
    List<Row> _rows = new();
    int _index, _top, _shownTop = -1;
    bool _dirty;
    Row? _selectedRow;

    public Pager(int pageSize) => _size = pageSize;
    public void SetPageSize(int pageSize) { if (_size == pageSize || pageSize < 1) return; _size = pageSize; _dirty = true; Refresh(); }

    public ObservableCollection<Row> Visible { get; } = new();
    public Row? Selected => _index >= 0 && _index < _rows.Count ? _rows[_index] : null;
    public int Index => _index;
    public IReadOnlyList<Row> AllRows => _rows;
    public int Top => _top;
    public string PageText { get; private set; } = "0/0";

    int MaxTop => Math.Max(0, _rows.Count - _size);

    // Werte für die Scrollleiste (Einheit: Zeilen); sichtbar nur, wenn es mehr Einträge als Platz gibt
    public double ScrollMax => MaxTop;
    public double ScrollViewport => _size;
    public bool ScrollVisible => _rows.Count > _size;

    public double ScrollValue
    {
        get => Math.Min(_top, MaxTop);
        set => SetTop((int)Math.Round(value));
    }

    /// <summary>Scrollleiste gezogen: Sichtfenster verschieben, Auswahl bleibt im sichtbaren Bereich.</summary>
    public void SetTop(int top)
    {
        if (_rows.Count == 0) return;
        top = Math.Clamp(top, 0, MaxTop);
        if (top == Math.Min(_top, MaxTop)) return;   // Scrollleiste meldet bei kurzer letzter Seite nur ihr Maximum zurück
        _top = top;
        _index = Math.Clamp(_index, _top, Math.Min(_rows.Count - 1, _top + _size - 1));
        Refresh();
    }

    public void Load(List<Row> rows, int index = 0, int? top = null)
    {
        _rows = rows;
        _index = Math.Clamp(index, 0, Math.Max(0, rows.Count - 1));
        _top = Math.Clamp(top ?? _index - _size / 2, 0, MaxTop);
        EnsureVisible();
        _dirty = true;
        Refresh();
    }

    public void Move(int delta)
    {
        if (_rows.Count == 0) return;
        _index = ((_index + delta) % _rows.Count + _rows.Count) % _rows.Count;
        EnsureVisible();
        Refresh();
    }

    /// <summary>
    /// Seitenwechsel mit Rotation. Jede Seite ist so lang wie die erste (<c>pageSize</c> Einträge); nur die letzte
    /// Seite darf kürzer sein. Die Markierung behält ihre Position innerhalb der Seite: Steht sie bei einer
    /// Seitenlänge von 10 auf Eintrag 5, ist sie nach „Seite vor“ auf Eintrag 15 (bzw. dem letzten Eintrag einer
    /// kürzeren Seite).
    /// Rotation in zwei Schritten: Auf der letzten Seite markiert „Seite vor“ zuerst den letzten Eintrag der Liste,
    /// erst der nächste Druck springt zur ersten Seite; auf der ersten Seite markiert „Seite zurück“ zuerst den
    /// ersten Eintrag, erst der nächste Druck springt zur letzten Seite.
    /// </summary>
    public void MovePage(int dir)
    {
        int n = _rows.Count;
        if (n == 0) return;

        if (dir > 0)
        {
            if (_top + _size >= n)                       // letzte Seite
            {
                if (_index != n - 1) { _index = n - 1; EnsureVisible(); Refresh(); return; }   // erst: letzter Eintrag
                int pos = Math.Clamp(_index - _top, 0, _size - 1);                          // Position in der Seite bleibt erhalten
                _top = 0;                                                                   // dann: Rotation zur ersten Seite
                _index = Math.Min(pos, n - 1);
                Refresh();
                return;
            }
        }
        else if (_top == 0)                              // erste Seite
        {
            if (_index != 0) { _index = 0; EnsureVisible(); Refresh(); return; }            // erst: erster Eintrag
            _top = ((n - 1) / _size) * _size;                                               // dann: Rotation zur letzten Seite
            _index = _top;
            Refresh();
            return;
        }

        int offset = Math.Clamp(_index - _top, 0, _size - 1);   // Position der Markierung in der Seite
        _top = dir > 0 ? _top + _size : Math.Max(0, _top - _size);
        _index = Math.Min(_top + offset, n - 1);
        Refresh();
    }

    /// <summary>Mausrad: markiert das nächste/vorherige Element (ohne Umbruch am Listenende).</summary>
    public void MoveClamped(int delta)
    {
        if (_rows.Count == 0) return;
        _index = Math.Clamp(_index + delta, 0, _rows.Count - 1);
        EnsureVisible();
        Refresh();
    }

    /// <summary>Verschiebt das Sichtfenster; die Auswahl bleibt im sichtbaren Bereich.</summary>
    public void Scroll(int delta)
    {
        if (_rows.Count == 0) return;
        _top = Math.Clamp(_top + delta, 0, MaxTop);
        _index = Math.Clamp(_index, _top, Math.Min(_rows.Count - 1, _top + _size - 1));
        Refresh();
    }

    public Row? Find(Func<Row, bool> predicate) => _rows.FirstOrDefault(predicate);

    public void SelectRow(Row row)
    {
        int i = _rows.IndexOf(row);
        if (i < 0) return;
        _index = i;
        EnsureVisible();
        Refresh();
    }

    void EnsureVisible()
    {
        if (_index < _top) _top = _index;
        else if (_index >= _top + _size) _top = _index - _size + 1;
        if (_top < 0) _top = 0;   // oben begrenzen; unten nicht: eine kürzere letzte Seite bleibt so stehen
    }

    void Refresh()
    {
        if (_selectedRow != null) _selectedRow.IsSelected = false;
        _selectedRow = Selected;
        if (_selectedRow != null) _selectedRow.IsSelected = true;

        if (_dirty || _top != _shownTop)
        {
            Visible.Clear();
            foreach (var r in _rows.Skip(_top).Take(_size)) Visible.Add(r);
            _shownTop = _top;
            _dirty = false;
        }

        PageText = _rows.Count == 0 ? "0/0" : $"{_index + 1}/{_rows.Count}";
        Raise(nameof(PageText));
        Raise(nameof(Selected));
        Raise(nameof(ScrollMax));
        Raise(nameof(ScrollViewport));
        Raise(nameof(ScrollVisible));
        Raise(nameof(ScrollValue));
    }
}
