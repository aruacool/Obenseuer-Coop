# Machines in co-op (batches 3-7 of the machine-check fixes)

Asked for by the user in chat on 2026-12-05 ("build them all"), after approving the batch plan ("Yes, batches").
One branch (feature/machines) and one release (dtail.15) for all remaining batches.

## Why

A guest in the host's world got "Not shared in co-op yet" on most machines. The rule used for every machine:
what is the guest's own (its money, its inventory, its mail, a container it holds open) stays on the guest;
what the machine does to the shared world runs on the area's authority.

## What each machine does now

| Machine | Guest | Authority |
|---|---|---|
| Item-input machine (PutItemSelection) | takes the input item and adds the output to the container it holds open (pushed back on close) | fires the option's relay and callback (MSEL) |
| Invoice payment machine | pays its own invoices with its own money, all local | - |
| Pay machine (InteractableMoney) | pays with its own money; on failure the local reject runs | fires the purchase outputs (MFIRE money) |
| Item remover (InteractableItemRemover) | items leave its inventory; the remover's relays are muted and recorded | fires the recorded relays (MFIRE relays) |
| Item remover needing a quest item | refused: "Only the host can hand in quest items here" | - |
| Rat trap | asks (MTRAP, keyed by the trap item's world id) | empties the trap with GuestServe: the catch goes to the guest, the removed world items broadcast GONE |
| Minitrain fuel tank / fuel pump | fills locally with its own fuel or money; the rise is sent as a delta (MFUEL) | adds the delta, broadcasts the level on change (1 s gap) and every 10 s (MTANK) |
| Mine train coupler | asks through InteractableSync | presses it; every other machine replays the press on its own copy |
| Parcel locker | its own parcels (its MailSystem) go straight to its inventory; the host's parcels in the lockers are refused | - |
| Mailbox | its own mail; inserting is refused while it carries quest mail | - |
| Phone | its own calls; answering an incoming call is refused ("Only the host can answer this call") | - |
| Computer, card table, Pajatso, furniture display, power meter, cash register | local (read-only, own money, or no effect) | - |

## Approaches considered

1. Authority runs the whole machine for the guest (like plant picking). Rejected for the item-input machine:
   its container is held open by the guest and pushed back on close, so the authority's output would be overwritten.
2. Guest runs its own part, authority fires the world effects (chosen). Keeps money and items per player,
   matches how the existing container, shop and stash sync already split ownership.
3. Leave them refused. Rejected: the user asked for them all.

## Left to in-game testing

Which relays each placed machine actually drives; whether rat traps in the world have world-item ids
(if not, the guest sees "This trap cannot be used in co-op yet").
