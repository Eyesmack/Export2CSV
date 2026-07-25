using System;
using System.Globalization;
using System.Text;
using UnityEngine;
using UnityEngine.UI;

namespace Export2CSV
{
    // Every mod needs exactly one class implementing ModMeta - this is ours.
    public class Main : ModMeta
    {
        // Runs once when the game first loads the mod.
        public override void Initialize(ModController.DLLMod parentMod)
        {
            Debug.Log("[Export2CSV]: Mod loaded!");
        }

        // Fills in this mod's little panel on the in-game Mods options screen.
        // parent is the panel we're decorating, and inGame tells us whether the
        // player is looking at this from the main menu or from inside a running game.
        public override void ConstructOptionsScreen(RectTransform parent, bool inGame)
        {
            // A short title, pinned to the top-left corner of the panel.
            var label = WindowManager.SpawnLabel();
            label.text = "Export to CSV";
            WindowManager.AddElementToElement(label.gameObject, parent.gameObject, new Rect(0, 0, 96, 32),
                new Rect(0, 0, 0, 0));

            // And a quick pointer to where the actual button lives, just underneath it.
            var infoLabel = WindowManager.SpawnLabel();
            infoLabel.text = "Look for the \"Export\" button in the main HUD to export your sales data.";
            WindowManager.AddElementToElement(infoLabel.gameObject, parent.gameObject, new Rect(0, 32, 300, 48),
                new Rect(0, 0, 0, 0));
        }

        // The game uses this to identify the mod when saving/loading, so keep it stable.
        public override string Name
        {
            get { return "Export2CSV"; }
        }
    }

    // Instantiated automatically once the mod loads. This is the class that actually
    // owns the HUD button and builds the export window when you click it.
    public class ExportModBehaviour : ModBehaviour
    {
        // Called when the player turns the mod on.
        public override void OnActivate()
        {
            // HUD.Instance doesn't exist yet at this point - mods can be activated from
            // the main menu, before any game (and therefore any HUD) exists. So we wait
            // for GameSettings.GameReady, which fires once a game has finished loading
            // and the player has full control, and add the button then.
            GameSettings.GameReady += AddHudButton;

            // But if the mod gets toggled on mid-session, with the HUD already up,
            // GameReady won't fire again - so just add the button right away too.
            if (HUD.Instance != null)
            {
                AddHudButton(null, EventArgs.Empty);
            }
        }

        // Called when the player turns the mod off - undo what OnActivate set up.
        public override void OnDeactivate()
        {
            GameSettings.GameReady -= AddHudButton;
        }

        // Adds our "Export" button to the HUD's bottom bar.
        private void AddHudButton(object sender, EventArgs e)
        {
            // Built-in icons can be listed in-game with the console command SHOW_ICONS.
            var icon = ObjectDatabase.GetIcon("Disk");

            // AddBottomButton doesn't take a click callback itself - it just returns a
            // MainBottomButton wrapping a normal UnityEngine.UI.Button, so we hook up
            // the click handler ourselves.
            var hudButton = HUD.Instance.AddBottomButton("Mods", "Export", "Export your company's sales data as a CSV file", icon);
            hudButton.Button.onClick.AddListener(OnExportButtonClicked);
        }

        // Tracks the currently-open export window, if any, so a second click knows to close it.
        private GameObject exportWindowInstance;

        // Wired up to the HUD button above. First click opens the export window;
        // clicking again (or using the window's own close button) closes it.
        public void OnExportButtonClicked()
        {
            // Comparing against null here relies on Unity's overridden equality check,
            // which also catches the case where the player closed the window some other
            // way (e.g. its own X button) - that destroys the GameObject but leaves our
            // C# reference technically non-null, and Unity knows to treat it as null anyway.
            if (exportWindowInstance != null)
            {
                UnityEngine.Object.Destroy(exportWindowInstance);
                exportWindowInstance = null;
                return;
            }

            ShowExportedCsv(BuildCsv());
        }

        // Builds the full CSV as one string: a header row, then one row per product
        // currently owned by the player's company.
        private static string BuildCsv()
        {
            var csv = new StringBuilder();
            csv.AppendLine("ProductName,Type,Category,LeadDesigner,ReleaseDate,Review,Creator,Publisher,ActiveUsers,Marketing,Price,Profit,Add-On,PastMonth,NetUnitsSold,Refunds,InStock,InStorage,HasSequel");

            var company = GameSettings.Instance.MyCompany;
            foreach (var product in company.Products)
            {
                csv.AppendLine(BuildProductRow(product));
            }

            return csv.ToString();
        }

        // Pops open a window with the CSV sitting in a read-only text box, already fully
        // selected, so the player just has to hit Ctrl+C.
        //
        // The obvious way to do this would be writing straight to
        // GUIUtility.systemCopyBuffer, but that doesn't work here. GUIUtility lives in
        // UnityEngine.IMGUIModule, which the game's source-mode mod compiler doesn't
        // reference, so it won't even compile. Reaching it via reflection instead gets
        // rejected too - the mod loader's own security scan blocks System.Reflection
        // outright. Neither of those problems shows up for a compiled DLL mod, only for
        // source-mode ones, but the Steam Workshop only accepts source mode, so we needed
        // a different way to get text onto the clipboard. An InputField's own
        // copy-on-Ctrl+C handling lives inside UnityEngine.UI's already-compiled code,
        // not ours, so it sidesteps both restrictions.
        //
        // The window itself is built by hand here rather than loaded from an XML file
        // too, since XML mod files can't be uploaded to the Workshop either.
        private void ShowExportedCsv(string csv)
        {
            var window = WindowManager.SpawnWindow();
            window.NonLocTitle = "Export2CSV";
            window.MinSize = new Vector2(500, 400);
            exportWindowInstance = window.gameObject;

            var label = WindowManager.SpawnLabel();
            label.text = "Press Ctrl+C to copy (already selected), then paste into a spreadsheet or text file.";
            WindowManager.AddElementToElement(label.gameObject, window.MainPanel, new Rect(8, 8, 480, 24), new Rect(0, 0, 0, 0));

            var inputField = WindowManager.SpawnInputbox();
            inputField.lineType = InputField.LineType.MultiLineNewline;
            inputField.text = csv;
            inputField.readOnly = true; // players can look and copy, not edit
            WindowManager.AddElementToElement(inputField.gameObject, window.MainPanel, new Rect(8, 40, 480, 320), new Rect(0, 0, 0, 0));

            // Focus the field and select every character in it, so Ctrl+C works the
            // instant the window appears - no clicking or dragging required.
            inputField.ActivateInputField();
            inputField.selectionAnchorPosition = 0;
            inputField.selectionFocusPosition = csv.Length;
        }

        // Small formatting helpers shared by every row below. InvariantCulture matters
        // because some locales use a comma as the decimal separator, which would quietly
        // turn one CSV field into two. F is for floats, D is for doubles.
        private static string F(float v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        private static string D(double v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        // Wraps a text field in quotes and escapes any quotes already inside it, so a
        // product name or designer name with a comma or quote mark can't break the CSV.
        private static string Q(string s)
        {
            return "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        }

        // Turns one product into a single CSV row, in the same column order as the
        // header built in BuildCsv above.
        private static string BuildProductRow(SoftwareProduct product)
        {
            // Duh
            var name = Q(product.Name);

            // The software type as shown in-game, e.g. "2D Editor".
            var type = Q(product.Type != null ? product.Type.ToString() : "");

            // Which category it falls into within that type.
            var category = Q(product.Category != null ? product.Category.Name : "");

            // Blank if nobody's been put in charge as lead designer yet.
            var designerName = Q(product.LeadDesigner != null ? product.LeadDesigner.FullName : "");

            // SDateTime's Day/Month are 0-indexed and RealYear = Year + 1900, so we build
            // our own yyyy-MM-dd string here instead of using the default ToString(),
            // which prints something like "20:33 Day 1/4 November 2016".
            var release = product.Release;
            var releaseDate = Q(string.Format("{0}-{1:D2}-{2:D2}", release.RealYear, release.Month + 1, release.Day + 1));

            // 0-1 here; in-game this same score is shown as 0-5 stars.
            var review = F(product.ReviewScore);

            // Whoever originally invented the product - not necessarily who owns it now.
            var creator = Q(product.Inventor);

            // Blank if the product is self-published rather than under a publishing deal.
            var publisher = Q(product.Publishing != null && product.Publishing.Publisher != null ? product.Publishing.Publisher.Name : "");

            // How many people are actively using it right now.
            var activeUsers = product.Userbase.ToString(CultureInfo.InvariantCulture);

            // product.Marketing looks like the obvious field to use here, but it always
            // reads 0. GetAwareness() is the real number behind it, and in-game it's
            // shown as a label rather than the raw value (None/Sparse/Prominent/
            // Widespread/Unavoidable/etc.) - which is exactly what
            // SoftwareType.GetAwarenessLabel converts it to.
            var marketing = Q(SoftwareType.GetAwarenessLabel(product.GetAwareness()));

            // Current retail price.
            var price = F(product.Price);

            // All-time profit, not just this month.
            var profit = D(product.Sum - product.Loss);

            // All-time profit from this product's add-ons specifically.
            var addOn = F(product.AddonProfit);

            // Profit from just the last month.
            var pastMonth = F(product.LastMonthGross);

            // Sold minus refunded, floored at 0 so a heavily-refunded product can't show negative.
            var netUnitsSold = (product.UnitSum > product.RefundSum ? product.UnitSum - product.RefundSum : 0)
                .ToString(CultureInfo.InvariantCulture);

            // How many refunds it's racked up over its whole lifetime.
            var refunds = product.RefundSum.ToString(CultureInfo.InvariantCulture);

            // Copies sitting on store shelves, ready to sell.
            var inStock = product.PhysicalCopies.ToString(CultureInfo.InvariantCulture);

            // Copies sitting on warehouse pallets, waiting for a courier to pick them up.
            // withStock=false gives just that pallet count; withStock=true would add
            // InStock on top, which we don't want since InStock is already its own column.
            var inStorage = GameSettings.Instance.GetPrintsInStorage(product, false)
                .ToString(CultureInfo.InvariantCulture);

            // Yes/No depending on whether a sequel exists.
            var hasSequel = product.HasSequel ? "Yes" : "No";

            return string.Join(",", name, type, category, designerName, releaseDate, review, creator, publisher,
                activeUsers, marketing, price, profit, addOn, pastMonth, netUnitsSold, refunds,
                inStock, inStorage, hasSequel);
        }
    }
}
