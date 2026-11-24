// Ported from ACEmulator/ACE@95ef426d Source/ACE.Server/Physics/Common/CellArray.cs (AGPL-3.0)
// with changes: retail's ordered array of (cell id, cell) pairs instead of a dictionary, so iteration follows insertion
// order as retail's does and nothing allocates once grown; a pair may hold a null cell (a cell whose landblock is not
// attached), as retail's add_cell stores one; remove_cell moves the last pair into the hole, as retail does.

using Lifestone.Data.Physics.World;

namespace Lifestone.Data.Physics.Transitions;

/// <summary>
/// The cells a sphere path or an object touches (retail <c>CELLARRAY</c>): ids with their cells, in the order they were
/// found, without duplicate ids.
/// </summary>
/// <remarks>Reused by its transition; grows by 8 like retail's <c>DArray</c> and never shrinks. Not thread-safe.</remarks>
internal sealed class CellArray
{
    private uint[] _ids = new uint[8];
    private PhysCell?[] _cells = new PhysCell?[8];

    // ACE's array (PhysicsCompat.OutsideCellSearchAce, test-only): a Dictionary that a new search does not empty, whose
    // removed entries leave holes the next additions fill, newest hole first (.NET's free list), and whose index is the
    // n-th live entry in slot order (ACE iterates Cells.Values.ElementAt(i) up to Cells.Count).
    private int _slots;
    private int[] _holes = new int[8];
    private int _holeCount;

    /// <summary>How many cells the array holds (retail <c>num_cells</c>).</summary>
    public int Count { get; private set; }

    /// <summary>
    /// Test-only (<see cref="PhysicsCompat.OutsideCellSearchAce"/>): true makes the array behave as ACE's, whose
    /// <see cref="Reset"/> keeps the cells of earlier searches; set by the owning transition. Retail is false.
    /// </summary>
    public bool AceKeepsCells;

    /// <summary>True once the outdoor cells around the path were added (retail <c>added_outside</c>).</summary>
    public bool AddedOutside;

    /// <summary>
    /// Retail <c>do_not_load_cells</c>: set while a static object's cells are found
    /// (<c>CPhysicsObj::calc_cross_cells_static</c>), which keeps an indoor object to its cell's visible cells.
    /// </summary>
    public bool DoNotLoadCells;

    /// <summary>The id at <paramref name="index"/>.</summary>
    public uint IdAt(int index) => _ids[AceKeepsCells ? SlotOf(index) : index];

    /// <summary>The cell at <paramref name="index"/>, or null when its landblock is not attached.</summary>
    public PhysCell? CellAt(int index) => _cells[AceKeepsCells ? SlotOf(index) : index];

    /// <summary>
    /// Empties the array and clears <see cref="AddedOutside"/> (retail sets <c>num_cells</c> and <c>added_outside</c> to 0).
    /// With <see cref="AceKeepsCells"/> only <see cref="AddedOutside"/> is cleared, as ACE's <c>find_cell_list</c> does
    /// (ObjCell.cs:337).
    /// </summary>
    public void Reset()
    {
        if (AceKeepsCells)
        {
            AddedOutside = false;
            return;
        }

        Clear();
    }

    /// <summary>Empties the array whatever the mode (a new transition: ACE builds a new array for each).</summary>
    public void Clear()
    {
        Array.Clear(_cells, 0, Math.Max(Count, _slots));
        Count = 0;
        _slots = 0;
        _holeCount = 0;
        AddedOutside = false;
    }

    /// <summary>
    /// Retail <c>CELLARRAY::add_cell</c> (11.4186 0x006B4FF0, 11.6096 0x006B5F30): appends the pair unless the id is
    /// already in the array.
    /// </summary>
    public void Add(uint cellId, PhysCell? cell)
    {
        if (AceKeepsCells)
        {
            AddAce(cellId, cell);
            return;
        }

        for (var i = 0; i < Count; i++)
        {
            if (_ids[i] == cellId)
            {
                return;
            }
        }

        if (Count == _ids.Length)
        {
            Array.Resize(ref _ids, Count + 8);
            Array.Resize(ref _cells, Count + 8);
        }

        _ids[Count] = cellId;
        _cells[Count] = cell;
        Count++;
    }

    /// <summary>
    /// Retail <c>CELLARRAY::remove_cell</c> (11.4186 0x006B4E80, 11.6096 0x006B5DC0): the last pair takes the place of the
    /// one at <paramref name="index"/>.
    /// </summary>
    public void RemoveAt(int index)
    {
        if (AceKeepsCells)
        {
            RemoveAtAce(index);
            return;
        }

        if (Count == 0)
        {
            return;
        }

        Count--;
        _ids[index] = _ids[Count];
        _cells[index] = _cells[Count];
        _cells[Count] = null;
    }

    /// <summary>True when <paramref name="cellId"/> is in the array.</summary>
    public bool Contains(uint cellId)
    {
        var end = AceKeepsCells ? _slots : Count;
        for (var i = 0; i < end; i++)
        {
            if (_ids[i] == cellId && (!AceKeepsCells || cellId != HoleId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The id a removed ACE entry leaves in its slot (no cell has id 0).</summary>
    private const uint HoleId = 0;

    private int SlotOf(int index)
    {
        var live = -1;
        for (var slot = 0; slot < _slots; slot++)
        {
            if (_ids[slot] != HoleId && ++live == index)
            {
                return slot;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(index));
    }

    private void AddAce(uint cellId, PhysCell? cell)
    {
        if (Contains(cellId))
        {
            return;
        }

        int slot;
        if (_holeCount > 0)
        {
            slot = _holes[--_holeCount];
        }
        else
        {
            if (_slots == _ids.Length)
            {
                Array.Resize(ref _ids, _slots + 8);
                Array.Resize(ref _cells, _slots + 8);
            }

            slot = _slots++;
        }

        _ids[slot] = cellId;
        _cells[slot] = cell;
        Count++;
    }

    private void RemoveAtAce(int index)
    {
        var slot = SlotOf(index);
        _ids[slot] = HoleId;
        _cells[slot] = null;
        if (_holeCount == _holes.Length)
        {
            Array.Resize(ref _holes, _holeCount + 8);
        }

        _holes[_holeCount++] = slot;
        Count--;
    }
}
