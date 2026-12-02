using System;
using System.Collections.Generic;
using System.Linq;
using TinyMetropolis.Models.Items;

namespace TinyMetropolis.Models.Factories;

public enum SlotState
{
    Free,
    Waiting,
    Producing,
    Ready
}

/// <summary>One entry of a factory queue: an item being (or waiting to be) produced, or ready to send.</summary>
public sealed class ProductionSlot
{
    public ProductionSlot(IItem item, double seconds)
    {
        Item = item;
        TotalSeconds = Math.Max(0.001, seconds);
        Remaining = Math.Max(0, seconds);
    }

    public IItem Item { get; }
    public double TotalSeconds { get; }

    /// <summary>Real seconds (at 1x) of production left; 0 = ready.</summary>
    public double Remaining { get; set; }

    public bool IsReady => Remaining <= 0;
    public double Progress => Math.Clamp(1 - Remaining / TotalSeconds, 0, 1);
}

/// <summary>
/// A factory (PhilCity: Fabrica). Each type defines what it makes, its price, the level that unlocks it
/// and whether it produces in parallel (all queue slots at once) or in sequence (one after the other).
/// The queue starts with 2 slots and can be expanded up to 8.
/// </summary>
public abstract class Factory
{
    public const int InitialQueueSize = 2;
    public const int MaxQueueSize = 8;

    public abstract BuildingType Type { get; }
    public abstract string Name { get; }
    public abstract int Price { get; }
    public abstract int UnlockLevel { get; }
    public abstract bool ProducesInParallel { get; }
    public abstract IItem[] Items { get; }

    /// <summary>Short label drawn on the map.</summary>
    public abstract string Label { get; }

    /// <summary>
    /// How many factories of this type the city may have at a level
    /// (PhilCity: CriarFabricaUseCase.ObterFabricasPermitidas). Only one of each, unless overridden.
    /// </summary>
    public virtual int MaxCount(int cityLevel) => 1;

    /// <summary>The next level that raises <see cref="MaxCount"/>, or null if it never grows again.</summary>
    public int? NextLevelForMore(int cityLevel)
    {
        var now = MaxCount(cityLevel);
        for (var level = cityLevel + 1; level <= City.MaxLevel; level++)
            if (MaxCount(level) > now) return level;
        return null;
    }

    public virtual int Upkeep => Math.Max(2, Price / 200);
    public virtual int PowerUse => 6;
    public virtual int WaterUse => 4;

    public int QueueSize { get; private set; } = InitialQueueSize;
    public List<ProductionSlot> Queue { get; } = new();

    public int FreeSpace => QueueSize - Queue.Count;
    public bool HasFreeSpace => FreeSpace > 0;
    public int ReadyCount => Queue.Count(s => s.IsReady);
    public bool IsProducing => Queue.Any(s => !s.IsReady);
    public bool CanExpand => QueueSize < MaxQueueSize;

    /// <summary>Price to add one more queue slot (PhilCity: PrecoEvolucao).</summary>
    public int ExpandPrice => ProducesInParallel ? 20000 : (QueueSize + 1) * 10000;

    public bool CanMake(IItem item) => Items.Contains(item);

    public SlotState StateOf(ProductionSlot slot)
    {
        if (slot.IsReady) return SlotState.Ready;
        if (ProducesInParallel) return SlotState.Producing;
        return Queue.FirstOrDefault(s => !s.IsReady) == slot ? SlotState.Producing : SlotState.Waiting;
    }

    public ProductionSlot Enqueue(IItem item)
    {
        if (!HasFreeSpace) throw new InvalidOperationException("The factory queue is full");
        var slot = new ProductionSlot(item, item.ProductionSeconds());
        Queue.Add(slot);
        return slot;
    }

    public void Remove(ProductionSlot slot) => Queue.Remove(slot);

    /// <summary>
    /// Sequential factories: true when a waiting item can swap places with the waiting item
    /// before (<paramref name="direction"/> = -1) or after (+1) it. The item in production never moves.
    /// </summary>
    public bool CanMove(ProductionSlot slot, int direction) => WaitingNeighbour(slot, direction) != null;

    /// <summary>Swaps a waiting item with the previous (-1) or next (+1) waiting item.</summary>
    public bool Move(ProductionSlot slot, int direction)
    {
        if (WaitingNeighbour(slot, direction) is not { } other) return false;
        var i = Queue.IndexOf(slot);
        var j = Queue.IndexOf(other);
        (Queue[i], Queue[j]) = (Queue[j], Queue[i]);
        return true;
    }

    private ProductionSlot? WaitingNeighbour(ProductionSlot slot, int direction)
    {
        if (ProducesInParallel || StateOf(slot) != SlotState.Waiting) return null;
        var waiting = Queue.Where(s => StateOf(s) == SlotState.Waiting).ToList();
        var k = waiting.IndexOf(slot) + Math.Sign(direction);
        return k >= 0 && k < waiting.Count ? waiting[k] : null;
    }

    public void Expand()
    {
        if (CanExpand) QueueSize++;
    }

    /// <summary>Restores the state from a save file.</summary>
    public void Load(int queueSize, IEnumerable<(IItem Item, double Remaining)> slots)
    {
        QueueSize = Math.Clamp(queueSize, InitialQueueSize, MaxQueueSize);
        Queue.Clear();
        foreach (var (item, remaining) in slots.Where(s => CanMake(s.Item)).Take(QueueSize))
            Queue.Add(new ProductionSlot(item, item.ProductionSeconds()) { Remaining = Math.Max(0, remaining) });
    }

    /// <summary>
    /// Runs production for the given seconds and returns the items that became ready.
    /// In sequence, time left over after an item finishes goes to the next one in the queue.
    /// </summary>
    public List<IItem> Advance(double seconds)
    {
        var finished = new List<IItem>();
        if (ProducesInParallel)
        {
            foreach (var slot in Queue.Where(s => !s.IsReady))
            {
                slot.Remaining -= seconds;
                if (!slot.IsReady) continue;
                slot.Remaining = 0;
                finished.Add(slot.Item);
            }

            return finished;
        }

        var time = seconds;
        foreach (var slot in Queue.Where(s => !s.IsReady))
        {
            slot.Remaining -= time;
            if (slot.Remaining > 0) break;
            time = -slot.Remaining;
            slot.Remaining = 0;
            finished.Add(slot.Item);
        }

        return finished;
    }
}
