# Item registration

An NPC can accept event items and give a reward for them. By default, it's the
**Golden Archer** in Devias, who accepts the Rena. Renas are dropped in the Blood
Castle.

With one click on the register button, the player hands in **all** accepted items of
the inventory at once. Equipped items and items of the personal store are not taken.

## Settings

The item registration plugin (`ItemRegistrationFeaturePlugIn`) contains one rule for each NPC:

| Setting | Meaning |
|---|---|
| NPC Number | The number of the NPC, e.g. 236 for the Golden Archer. |
| Accepted Item Group, Number and Level | The accepted item. Items of other levels are not touched: a Rena of level 3 is the Sign of Lord for the Castle Siege. |
| Required Items Count | The number of items for one reward. |
| Reward Zen | The zen for one reward. If it would exceed the maximum of the inventory, only as many items are taken as possible. |
| Reward Drop Item Group | Optional: an item which is dropped next to the player for each reward, with the chance of the group. |
| Items per Bonus | The number of items for one bonus item. All items which the character ever registered count. 0 switches it off. |
| Bonus Items | The bonus items as group/number, of which one is chosen randomly. They go into the inventory; without enough space, nothing is registered. |

On the classic server, each Rena gives 5,000,000 zen, and every 10th a Jewel of
Bless, Soul or Chaos.
