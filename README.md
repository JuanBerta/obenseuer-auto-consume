# Obenseuer Auto Consume

A BepInEx 6 mod for Obenseuer that uses food, drinks, coffee, hygiene items, cigarettes and an empty bottle for you when a need reaches the limit you set.

## What it does

- Checks your needs every 2 seconds (automatic mode, on by default) or when you press **Shift + F9**.
- Takes the best matching item from your **inventory and backpack** and uses it exactly as if you had clicked it.
- **Bank Inventory:** if nothing suitable is in your inventory or backpack and the Bank Inventory mod is installed, it takes one item from the bank and uses it (`UseBankInventory` under `[Bank]`, on by default). Your own items are always used first. The same safety rules apply.
- Needs and their default limits (they match the bars in the HUD):

| Need | Default | Uses |
|---|---|---|
| Satiety | at 50 or below | food |
| Hydration | at 50 or below | drinks |
| Rest | at 25 or below | coffee and similar |
| Cleanliness | at 50 or below | hygiene items |
| Toilet reserve | at 15 or below | pees into an empty bottle (waits if someone can see you) |
| Alcohol, smoking, mushroom craving | at 90 or above | the matching item |

- **Which item first** (changeable in game): the one that spoils first, the one that makes you happiest, the one that makes you feel worst, or **Keep expectations**: items that hold your expectation level where it is (the plainest one that does, to save the nicer ones), and items that lower it only when there is nothing else in the inventory, backpack or bank.
- **Expectations goal** (Off / Raise / Lower, in the panel): Raise picks the nicest items until your expectation level is at its maximum, Lower picks the worst until it is at its minimum (the MAX_EXPECTATIONS and MIN_EXPECTATIONS achievements). It also tops up food, drink and hygiene before the usual limit (`UseExtraItems`, `TopUpBelow`), since each item moves the level only a little. Lower makes you feel worse on purpose.
- **Order:** your inventory and backpack first, then the Bank Inventory bank, only for a real need.
- **Stolen goods:** used by default (`UseStolenItems`); turn it off to leave them alone. Using them in front of a witness is a crime, so they are only used while nobody sees you (`StolenOnlyWhenUnwitnessed`).
- **Safety:** never beer for hunger or a cigarette for tiredness, never sleeping pills, laxatives or radioactive items. Items that take health or cause bleeding are only used while you also carry something that gives health (can be switched off). It will not eat or drink something that would push you into an urgent toilet need.
- It pauses while a menu is open, while you sleep and while an item animation plays.

## Food variety

The game lifts your mood less each time you repeat a food or drink. With **Food variety restores mood** (on by default), eating or drinking one thing also wears that penalty off your other foods and drinks, so variety brings the mood back faster. It works for things you consume by hand too. `Strength` under `[Variety]` sets how much.

## Settings in game

Open the inventory: the **Auto Consume** button is at the bottom left. The panel has the automatic switch, the item order, a switch and a limit slider for every need (a mark on the slider shows where the bar is now) and a **Check now** button.

Everything is also in `BepInEx/config/JuanBerta.Obenseuer.AutoConsume.cfg` (hotkey, check interval, notifications, panel on/off).

## Not included

Bowel (the game has no bottle option for it) and the gambling craving.

## Install

Extract into the Obenseuer folder (BepInEx 6 be.697 or newer). The DLL goes to `BepInEx/plugins/Obenseuer-AutoConsume/`. The mod does not change your saves; remove the DLL to uninstall.

## Build

`dotnet build -c Release` (set `/p:ObenseuerDir=...` if the game isn't in the default Steam folder).
