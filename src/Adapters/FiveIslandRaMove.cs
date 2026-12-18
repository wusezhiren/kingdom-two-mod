using System.Diagnostics.CodeAnalysis;
using UnityEngine;
using Place = KingdomThreeIslands.Adapters.FiveIslandRaCargo.Place;

namespace KingdomThreeIslands.Adapters;

internal sealed partial class FiveIslandRaSite
{
    private sealed record Move(FiveIslandRaCargo Before, Player Player, int Index,
        CargoType Type, Place From, Place To, PayableComponent Payment);
    private Move? pending;
    private FiveIslandRaCargo? confirmedCargo;
    private bool checkingPayment;
    // A failed move stays blocked until the host verifies a new binding.
    internal bool CheckpointBlocked => Moving || checkingPayment || disposed;

    internal bool TryReadConfirmed([NotNullWhen(true)] out FiveIslandRaCargo? result)
    {
        result = null;
        if (Environment.CurrentManagedThreadId != thread || CheckpointBlocked || preparing ||
            confirmedCargo == null) return false;
        checkingPayment = true;
        try
        {
            if (!FiveIslandRaCargo.TryRead(level, wire.Project, SameSite, out var current) ||
                current != confirmedCargo || !NativeStateMatches(current)) return false;
            result = current;
            return true;
        }
        catch (Exception) { return false; }
        finally { checkingPayment = false; }
    }

    // Sample only on the stable side of a move or after binding a restored
    // scene. The collector's native state values are not persistent slot IDs.
    private bool NativeStateMatches(FiveIslandRaCargo expected)
    {
        if (!SameSite()) return false;
        var empty = PlayerCargoCollector.State.Uncollected;
        var placed = PlayerCargoCollector.State.Collected;
        if (empty == placed) return false;
        var positions = new[] { expected.First, expected.Second, expected.Statue };
        for (int i = 0; i < wire.Slots.Length; i++)
        {
            var slot = wire.Slots[i];
            var occupied = positions.Contains(Place.Delivered(i + 1));
            if (slot.IsPlaced != occupied ||
                slot.RetrieveData()?.TryCast<PlayerCargoCollectorSaveData>() is not { } saved ||
                saved.PlayerCargoCollectorState != (occupied ? placed : empty) || slot.IsPlaced != occupied)
                return false;
        }
        foreach (var position in positions)
        {
            if (position.Kind != FiveIslandRaCargo.Kind.Carried) continue;
            var kingdom = Managers._Inst.kingdom;
            var owner = position.Value == 1 ? kingdom.playerOne : kingdom.playerTwo;
            var resource = wire.Slots[position == expected.Statue ? 2 : 0]._expectedCargo;
            if (owner == null || !Local(owner, position.Value - 1) || owner.CargoCarrier == null ||
                owner.CargoCarrier.CargoData != resource ||
                owner.Persistent_IBehaviour_RetrieveData()?.TryCast<PlayerIslandData>() is not { } data ||
                data.playerId != owner.playerId || data.carryingCargoDataID != resource.ID ||
                data.carryingCargoVariant != owner.CargoCarrier.CarryingCargoVariant ||
                owner.CargoCarrier.CargoData != resource || !Local(owner, position.Value - 1)) return false;
        }
        return SameSite();
    }

    private bool SameSite()
    {
        Session();
        return Here(wire.Project.gameObject) && wire.Project.isActiveAndEnabled &&
            wire.Project._collectors.Count == wire.Slots.Length &&
            wire.Slots.Select((s, i) => wire.Project._collectors[i] == s &&
                controls.TryGetValue(s._payable.Pointer, out var pair) &&
                pair.Payment == s._payable && pair.Owner == s && s._payable._owner?.Pointer == s.Pointer)
                .All(x => x);
    }

    // Call once at the native commit boundary, not during selection or each
    // coin animation. The host supplies its last authenticated cargo state.
    internal bool TryBeginMove(Payable payment, Player player, FiveIslandRaCargo expected)
    {
        if (Environment.CurrentManagedThreadId != thread || disposed || Moving || preparing || checkingPayment ||
            !prerequisitesOpen || expected?.Valid != true || pending != null ||
            confirmedCargo != null && confirmedCargo != expected) return false;
        checkingPayment = true;
        try
        {
            if (payment == wire.Payment || !CanUse(payment, player, _ => false) ||
                payment.forceBlockPayment || !SameSite() ||
                !FiveIslandRaCargo.TryRead(level, wire.Project, SameSite, out var before) ||
                before != expected || !NativeStateMatches(before) ||
                !CanUse(payment, player, _ => false) || payment.forceBlockPayment) return false;
            var (p, owner) = controls[payment.Pointer];
            int index = player.playerId;
            var carried = Place.Carried(index + 1);
            int id = Array.FindIndex(wire.Slots, s => s._payable == p);
            if (id >= 0)
            {
                var slot = wire.Slots[id];
                pending = new(before, player, index, slot._expectedCargo._cargoType,
                    carried, Place.Delivered(id + 1), p);
            }
            else
            {
                var item = One<PlayerCargo>(p.gameObject);
                if (item != owner || !item.isActiveAndEnabled) return false;
                var type = Cargo(p.gameObject, wire);
                var ground = Place.Ground(item.transform.localPosition.x);
                if (type == CargoType.StatueOfRa ? ground != before.Statue :
                    ground != before.First && ground != before.Second) return false;
                pending = new(before, player, index, type, ground, carried, p);
            }
            return Moving = true;
        }
        catch (Exception) { return false; }
        finally { checkingPayment = false; }
    }

    // Call once after the native action settles. Consume even on failure so
    // a later, unrelated action cannot satisfy an earlier payment. Rebind on
    // failure, after the host checks the scene against its previous evidence.
    internal bool TryFinishMove([NotNullWhen(true)] out FiveIslandRaCargo? observed)
    {
        observed = null;
        if (Environment.CurrentManagedThreadId != thread || disposed || pending is not { } move) return false;
        pending = null;
        try
        {
            bool Verified() => SameSite() && Local(move.Player, move.Index);
            if (!FiveIslandRaCargo.TryRead(level, wire.Project, Verified, out var after) ||
                !move.Before.AllowsMove(after, move.Type, move.From, move.To) ||
                !NativeStateMatches(after) || !Verified()) return false;
            if (move.To.Kind == FiveIslandRaCargo.Kind.Carried)
            {
                // A different mirror could have disappeared at the same time.
                if (move.Payment != null && Here(move.Payment.gameObject)) return false;
            }
            else if (wire.Slots[move.To.Value - 1]._payable != move.Payment) return false;
            confirmedCargo = observed = after;
            Moving = false;
            return true;
        }
        catch (Exception) { return false; }
    }
}
