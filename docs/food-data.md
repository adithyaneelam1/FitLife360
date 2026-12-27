# Food data for the starter import

The starter food data is not in this repository. It contains values from the Indian Food Composition Tables 2017 (IFCT 2017), and permission to redistribute them publicly has not been confirmed.

FitLife360 builds and runs without it. Only **Admin > Foods > Import starter foods** needs it; without the file, that page says that no data is included. Foods can still be added by hand.

## Add your own data

1. Copy `tools/food-sample-review/food-data.example.json` to `tools/food-sample-review/first-10-foods.json`. Git ignores this name.
2. Replace the example with your foods. Only use data that you are allowed to use.
3. **Rebuild** the solution (not just Build). The file is embedded in `FitLife360.Services.dll`.
4. Sign in as an Admin, open **Import starter foods** and check the preview. Nothing is saved until you confirm.

`tools/FoodImport/Import-StarterFoods.ps1` uses the same data and also shows a preview first.

## Rules for the file

- Exactly 10 foods, each with one nutrition profile. Values are per 100 g.
- `slug` is the food name in lower case with hyphens. `categorySlug` is an existing category, such as `fruits`.
- Each food has one Telugu (`te`) and one Hindi (`hi`) name. The English name is `name`.
- Every `sourceKey` must be listed under `sources`. Sources that are not in the database yet are added by the import.
- Leave out a value that the source does not give, or use `null`. Never write 0 for a missing value.
- `sourceEnergy` is optional and in kJ. If you also give `ENERGY` in kcal, it must match (1 kcal = 4.184 kJ).

Foods arrive as Draft, and nutrition and health notes as Unverified. An Admin must review them before they are public.

## Before you share a build

If the data file was present when you built, `FitLife360.Services.dll` contains it. Do not attach such a build to a public release unless you may redistribute the data. To build without the data, move the file out of the folder and rebuild.
