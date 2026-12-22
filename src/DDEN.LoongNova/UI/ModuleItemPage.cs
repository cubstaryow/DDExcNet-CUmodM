using DDEN.Shared;
using UnityEngine;

namespace DDEN.LoongNova
{
    internal sealed class ModuleItemPage
    {
        private sealed class Card
        {
            internal readonly string Id, Key;
            internal Card(string id, string key) { Id = id; Key = key; }
        }
        private static readonly Card[] Cards =
        {
            new Card(Registration.SupplyAccessCardId, "supplyAccessCard"),
            new Card(Registration.NutritionId,"nutrition"), new Card(Registration.ShieldId, "shield"), new Card(Registration.SmelterId,"smelter"), new Card(Registration.TacticalGogglesId, "tacticalGoggles"), new Card(DroneCatalog.Id, "utilityDrone"), new Card(SpatialCatalog.ChargerId, "recharger"), new Card(SpatialCatalog.CrateId, "spatialCrate"), new Card(SpatialCatalog.MaterialCrateId, "materialCrate"), new Card(SpatialCatalog.MaterialCrateV2Id, "materialCrateV2"), new Card(SpatialCatalog.MembraneId, "membrane"), new Card(SpatialCatalog.ComponentId, "spatialComponent"),
            new Card(SupplyCrateRules.SealedId, "supplySealed"), new Card(SupplyCrateRules.OpenId, "supplyOpen"), new Card(DisposableSupplyRules.Id, "disposableSupply"),
            new Card(Registration.ComputeChipId, "computeChip"), new Card(Registration.EnergyComponentId, "energyComponent"),
            new Card(Registration.QuantumRegisterId, "quantumRegister"), new Card(Registration.ElectromagneticDriveId, "electromagneticDrive"),
            new Card(MedicalCatalog.CirculationId,"circulation"), new Card(MedicalCatalog.AwakeningId,"awakening"), new Card(MedicalCatalog.ResilienceId,"resilience"),
            new Card(MedicalCatalog.InjectorId, "injector"), new Card(MedicalCatalog.RegenerationId, "regeneration"), new Card(MedicalCatalog.MedicalId, "medical"), new Card(MedicalCatalog.EmptyId, "emptyAmpoule"), new Card(CannonAmmoState.RevivalId, "revival"), new Card(Registration.BeltId, "belt"), new Card(Registration.GunId, "gun"),
            new Card(Registration.CellId, "cell"), new Card(Registration.WrenchId, "wrench"),
            new Card(Registration.ChargeGunId, "charge"), new Card(CannonAmmoState.BioId, "bio"), new Card(CannonAmmoState.DemolitionId, "demo"), new Card(CannonAmmoState.DrillId, "drill"), new Card(CannonAmmoState.DrainId, "drain"), new Card(CannonAmmoState.BreachId, "breach"), new Card(CannonAmmoState.CarrierId, "carrier"), new Card(CannonAmmoState.ExplosiveId, "explosive"), new Card(Registration.PickaxeId, "pickaxe"), new Card(Registration.MatterId, "matter"), new Card(Registration.DragonId, "dragon"),
            new Card(FluidCatalog.Id, FluidCatalog.Key)
        };
        private readonly Color _copper = new Color(0.93f, 0.55f, 0.28f);
        private Vector2 _scroll;
        private int _selected;
        private bool _recipe;

        internal void Draw(Rect area)
        {
            float width = Mathf.Max(1, area.width - 20);
            var selected = Cards[_selected];
            string detail = Text(selected, _recipe ? "Recipe" : "Description");
            if (_recipe) detail = RecipeUnlocks.CatalogDetail(selected.Id, detail);
            float textHeight = DdenUI.Wrap.CalcHeight(new GUIContent(detail), Mathf.Max(1, width - 32));
            float gridHeight = ItemCardLayout.GridHeight(width, Cards.Length);
            float detailHeight = textHeight + 86;
            float total = gridHeight + detailHeight + 20;
            _scroll = DdenUI.BeginScrollView(area, _scroll, new Rect(0, 0, width, Mathf.Max(area.height, total)));
            try { DrawContent(width, gridHeight, detailHeight, detail); }
            finally { DdenUI.EndScrollView(); }
        }

        private void DrawContent(float width, float gridHeight, float detailHeight, string detail)
        {
            float y = 0;
            int columns = ItemCardLayout.Columns(width);
            float cardWidth = ItemCardLayout.CardWidth(width);
            for (int i = 0; i < Cards.Length; i++)
            {
                var box = new Rect((i % columns) * (cardWidth + ItemCardLayout.Gap),
                    y + (i / columns) * (ItemCardLayout.Height + ItemCardLayout.Gap), cardWidth, ItemCardLayout.Height);
                DrawCard(box, i);
            }
            y += gridHeight + 8;
            var selected = Cards[_selected];
            var panel = new Rect(0, y, width, detailHeight);
            DdenUI.Fill(panel, DdenUI.Panel);
            DdenUI.Fill(new Rect(0, y, 3, detailHeight), _copper);
            DdenUI.Label(new Rect(16, y + 10, width - 32, 24), Text(selected, "Name"), DdenUI.Title);
            float tabWidth = Mathf.Min(110, (width - 42) * 0.5f);
            if (DdenUI.Button(new Rect(16, y + 36, tabWidth, 24), Registration.Text("infoTab"), !_recipe)) _recipe = false;
            if (DdenUI.Button(new Rect(26 + tabWidth, y + 36, tabWidth, 24), Registration.Text("recipeTab"), _recipe)) _recipe = true;
            DdenUI.Label(new Rect(16, y + 70, width - 32, detailHeight - 76), detail, DdenUI.Wrap);
        }

        private void DrawCard(Rect box, int index)
        {
            bool selected = index == _selected;
            var card = Cards[index];
            DdenUI.Fill(box, selected ? DdenUI.PanelAlt : DdenUI.Panel);
            DdenUI.Frame(box, selected ? _copper : DdenUI.AccentDim);
            DdenUI.Fill(new Rect(box.x, box.y, 3, box.height), selected ? _copper : DdenUI.AccentDim);
            var icon = new Rect(box.x + 12, box.y + 12, 44, 44);
            DdenUI.Fill(icon, DdenUI.Bg);
            var iconBox = new Rect(icon.x + 4, icon.y + 4, 36, 36);
            var sprite = PreviewSprite(card.Id);
            if (sprite == null) DdenUI.DrawItemIcon(iconBox, card.Id);
            else
            {
                var source = sprite.textureRect;
                var fit = new ImageFit(iconBox.width, iconBox.height, source.width, source.height);
                DdenUI.DrawSprite(new Rect(iconBox.x + fit.X, iconBox.y + fit.Y, fit.Width, fit.Height), sprite);
            }
            float textX = box.x + 66;
            float textWidth = Mathf.Max(1, box.width - 76);
            string name = Text(card, "Name");
            DdenUI.Label(new Rect(textX, box.y + 5, textWidth, 22), DdenUI.ElideToWidth(name, textWidth, DdenUI.Row), DdenUI.Row);
            DdenUI.Label(new Rect(textX, box.y + 29, textWidth, 38), Text(card, "Card"), DdenUI.Wrap);
            DdenUI.Hover(box, name + "\n" + Text(card, "Description"));
            if (GUI.Button(box, GUIContent.none, GUIStyle.none)) _selected = index;
        }

        // Catalog artwork shows the complete item rather than a live instance's load state.
        private static string Text(Card card, string suffix) => card.Id == PoweredExoskeleton.ItemId
            ? ExoRegistration.Text(suffix.ToLowerInvariant()) : Registration.Text(card.Key + suffix);

        private static Sprite PreviewSprite(string id)
        {
            if (id == SpatialCatalog.ChargerId) return Registration.RechargerActiveSprite;
            if (id == MedicalCatalog.InjectorId) return Registration.InjectorLoadedSprite;
            if (id == Registration.GunId) return Registration.GunLoadedSprite;
            if (id == Registration.ChargeGunId) return Registration.CannonSprite;
            return null;
        }

    }
}
