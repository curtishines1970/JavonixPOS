using System.Globalization;
using ClosedXML.Excel;
using CsvHelper;
using CsvHelper.Configuration;
using JavonixPOS.Core.Models;
using JavonixPOS.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace JavonixPOS.Infrastructure.Import;

public sealed class ImportRow
{
    public int RowNumber { get; set; }
    public string Name { get; set; } = "";
    public string Sku { get; set; } = "";
    public string Barcode { get; set; } = "";
    public string Category { get; set; } = "";
    public decimal? Price { get; set; }
    public decimal? Cost { get; set; }
    public decimal? Quantity { get; set; }
    public decimal? ReorderLevel { get; set; }
    public bool? Taxable { get; set; }
    public int? MinimumAge { get; set; }
    public bool? TrackStock { get; set; }
    public string Color { get; set; } = "";
    public string Problem { get; set; } = "";
    public bool IsNew { get; set; }
}

public sealed class ImportPreview
{
    public List<ImportRow> Rows { get; } = new();
    public int NewCount => Rows.Count(r => r.Problem.Length == 0 && r.IsNew);
    public int UpdateCount => Rows.Count(r => r.Problem.Length == 0 && !r.IsNew);
    public int ProblemCount => Rows.Count(r => r.Problem.Length > 0);
    public List<string> NewCategories { get; } = new();
}

/// <summary>
/// Reads inventory from Excel (.xlsx) or CSV. Column names are matched loosely
/// ("Item", "Product name", "UPC", "Qty", "On hand"…) so owners can use the sheet they already have.
/// Rows match existing products by SKU, then barcode, then exact name.
/// </summary>
public sealed class InventoryImporter(PosData data, SaleService sales)
{
    static readonly Dictionary<string, string[]> Aliases = new()
    {
        ["name"] = ["name", "item", "itemname", "product", "productname", "description", "title"],
        ["sku"] = ["sku", "itemnumber", "item#", "code", "productcode", "partnumber", "stocknumber"],
        ["barcode"] = ["barcode", "upc", "ean", "gtin", "scancode"],
        ["category"] = ["category", "department", "dept", "group", "type"],
        ["price"] = ["price", "retail", "retailprice", "sellprice", "saleprice", "unitprice"],
        ["cost"] = ["cost", "unitcost", "wholesale", "costprice"],
        ["quantity"] = ["quantity", "qty", "onhand", "stock", "count", "inventory", "qtyonhand"],
        ["reorder"] = ["reorder", "reorderlevel", "reorderpoint", "min", "minimum", "lowstock"],
        ["taxable"] = ["taxable", "tax", "istaxable"],
        ["age"] = ["minimumage", "minage", "age", "agerestriction"],
        ["color"] = ["color", "colour", "buttoncolor"],
        ["track"] = ["trackstock", "trackinventory", "track", "inventorytracked", "countstock"]
    };

    public async Task<ImportPreview> PreviewAsync(string path)
    {
        var table = Path.GetExtension(path).Equals(".xlsx", StringComparison.OrdinalIgnoreCase) ? ReadExcel(path) : ReadCsv(path);
        var preview = new ImportPreview();
        if (table.Count == 0) return preview;

        var header = table[0].Select(Normalize).ToList();
        int Col(string field) => header.FindIndex(h => Aliases[field].Contains(h));
        var cols = Aliases.Keys.ToDictionary(k => k, Col);
        if (cols["name"] < 0 && cols["sku"] < 0 && cols["barcode"] < 0)
            throw new InvalidOperationException("The first row must have column names, including at least Name, SKU or Barcode.");

        var products = await data.GetProductsAsync(includeInactive: true);
        var categories = (await data.GetCategoriesAsync()).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        for (int i = 1; i < table.Count; i++)
        {
            var cells = table[i];
            string Get(string f) => cols[f] >= 0 && cols[f] < cells.Count ? cells[cols[f]].Trim() : "";
            if (cells.All(string.IsNullOrWhiteSpace)) continue;

            var row = new ImportRow
            {
                RowNumber = i + 1,
                Name = Get("name"), Sku = Get("sku"), Barcode = Get("barcode"), Category = Get("category"),
                Price = Money(Get("price")), Cost = Money(Get("cost")), Quantity = Money(Get("quantity")),
                ReorderLevel = Money(Get("reorder")), Taxable = Bool(Get("taxable")),
                MinimumAge = int.TryParse(Get("age"), out var a) ? a : null, Color = Get("color"),
                TrackStock = Bool(Get("track"))
            };
            var match = Match(products, row);
            row.IsNew = match == null;
            if (row.IsNew && row.Name.Length == 0) row.Problem = "New item needs a name";
            else if (row.IsNew && row.Price == null) row.Problem = "New item needs a price";
            else if (Get("price").Length > 0 && row.Price == null) row.Problem = "Price isn't a number";
            if (row.Category.Length > 0 && !categories.Contains(row.Category) && !preview.NewCategories.Contains(row.Category, StringComparer.OrdinalIgnoreCase))
                preview.NewCategories.Add(row.Category);
            preview.Rows.Add(row);
        }
        return preview;
    }

    public async Task<int> ApplyAsync(ImportPreview preview, string employeeName)
    {
        var palette = new[] { "#2F6F4E", "#B3412E", "#2E5E8C", "#C08A1E", "#6B4C8A", "#3E7C7A" };
        var existingCats = await data.GetCategoriesAsync();
        int n = existingCats.Count;
        foreach (var name in preview.NewCategories)
            await data.SaveAsync(new Category { Name = name, Color = palette[n % palette.Length], SortOrder = n++ });
        var cats = (await data.GetCategoriesAsync()).ToDictionary(c => c.Name, c => c.Id, StringComparer.OrdinalIgnoreCase);
        var taxes = await data.GetTaxRatesAsync();
        var products = await data.GetProductsAsync(includeInactive: true);

        int applied = 0;
        foreach (var row in preview.Rows.Where(r => r.Problem.Length == 0))
        {
            var p = Match(products, row) ?? new Product { TrackInventory = true };
            bool isNew = p.Name.Length == 0 && row.IsNew;
            if (row.Name.Length > 0) p.Name = row.Name;
            if (row.Sku.Length > 0) p.Sku = row.Sku;
            if (row.Barcode.Length > 0) p.Barcode = row.Barcode;
            if (row.Category.Length > 0 && cats.TryGetValue(row.Category, out var cid)) p.CategoryId = cid;
            if (row.Price != null) p.Price = row.Price.Value;
            if (row.Cost != null) p.Cost = row.Cost.Value;
            if (row.ReorderLevel != null) p.ReorderLevel = row.ReorderLevel.Value;
            if (row.Taxable == false) p.TaxMode = TaxMode.Exempt;
            else if (row.Taxable == true && p.TaxMode == TaxMode.Exempt) p.TaxMode = TaxMode.StoreDefault;
            if (row.MinimumAge != null) p.MinimumAge = row.MinimumAge.Value;
            if (row.Color.StartsWith('#')) p.Color = row.Color;
            if (row.TrackStock != null) p.TrackInventory = row.TrackStock.Value;   // menu items made to order: No

            // quantity is applied as a stock count (an adjustment), never by overwriting the number,
            // so sales happening on other registers during the import are not lost
            var current = p.QuantityOnHand;
            await data.SaveAsync(p);
            if (isNew) products.Add(p);
            if (p.TrackInventory && row.Quantity != null && row.Quantity.Value != current)
                await sales.AdjustStockAsync(p.Id, row.Quantity.Value - current, isNew ? "Imported" : "Import count", employeeName);
            applied++;
        }
        return applied;
    }

    /// <summary>Writes a starter spreadsheet with the expected columns and two example rows.</summary>
    public static void WriteTemplate(string path)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Inventory");
        string[] head = ["Name", "SKU", "Barcode", "Category", "Price", "Cost", "Quantity", "Reorder level", "Taxable", "Minimum age", "Color", "Track stock"];
        for (int i = 0; i < head.Length; i++) ws.Cell(1, i + 1).Value = head[i];
        object[][] rows =
        [
            ["500 Gram Cake - Thunder Valley", "FW-500-TV", "012345678905", "Aerials", 59.99, 28.50, 24, 6, "Yes", 18, "#B3412E", "Yes"],
            ["Bottled Water", "BEV-WATER", "078000000001", "Drinks", 2.00, 0.35, 120, 24, "No", 0, "", "Yes"]
        ];
        for (int r = 0; r < rows.Length; r++)
            for (int c = 0; c < rows[r].Length; c++)
                ws.Cell(r + 2, c + 1).Value = XLCellValue.FromObject(rows[r][c]);
        var header = ws.Range(1, 1, 1, head.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4D3A");
        header.Style.Font.FontColor = XLColor.White;
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);
        wb.SaveAs(path);
    }

    // ------------------------------------------------------------------ helpers
    static Product? Match(List<Product> products, ImportRow r) =>
        (r.Sku.Length > 0 ? products.FirstOrDefault(p => p.Sku.Equals(r.Sku, StringComparison.OrdinalIgnoreCase)) : null)
        ?? (r.Barcode.Length > 0 ? products.FirstOrDefault(p => p.Barcode == r.Barcode) : null)
        ?? (r.Sku.Length == 0 && r.Barcode.Length == 0 && r.Name.Length > 0
            ? products.FirstOrDefault(p => p.Name.Equals(r.Name, StringComparison.OrdinalIgnoreCase)) : null);

    static string Normalize(string h) => new string(h.ToLowerInvariant().Where(c => char.IsLetterOrDigit(c) || c == '#').ToArray());

    static decimal? Money(string s)
    {
        s = s.Replace("$", "").Replace(",", "").Trim();
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) ? v : null;
    }

    static bool? Bool(string s) => s.Trim().ToLowerInvariant() switch
    {
        "y" or "yes" or "true" or "1" or "x" => true,
        "n" or "no" or "false" or "0" => false,
        _ => null
    };

    static List<List<string>> ReadCsv(string path)
    {
        using var reader = new StreamReader(path);
        using var csv = new CsvParser(reader, new CsvConfiguration(CultureInfo.InvariantCulture) { BadDataFound = null, DetectDelimiter = true });
        var rows = new List<List<string>>();
        while (csv.Read()) rows.Add(csv.Record?.ToList() ?? new List<string>());
        return rows;
    }

    static List<List<string>> ReadExcel(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var wb = new XLWorkbook(stream);
        var ws = wb.Worksheets.First();
        var used = ws.RangeUsed();
        var rows = new List<List<string>>();
        if (used == null) return rows;
        foreach (var row in used.Rows())
            rows.Add(row.Cells(1, used.ColumnCount()).Select(c => c.DataType == XLDataType.Number
                ? c.GetDouble().ToString("0.####", CultureInfo.InvariantCulture)   // keeps long barcodes intact
                : c.GetFormattedString()).ToList());
        return rows;
    }
}
