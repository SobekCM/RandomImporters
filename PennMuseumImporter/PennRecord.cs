using CsvHelper.Configuration.Attributes;

namespace PennMuseumImporter
{
    /// <summary> One row of Egyptian_WithImages.csv (built earlier by scanning Penn Museum's
    /// object_images.php per object) - all 32 original Penn Open Access columns, plus the two
    /// columns the scan added: irn and image_urls (";"-separated list of ready-to-use JPEG
    /// URLs). Unlike Cleveland's export, Penn's multi-value fields use "," as the delimiter
    /// (e.g. creator: "Tuthmosis III,Tuthmosis IV"), not ";", and there's no Python-repr-style
    /// empty placeholder quirk here - confirmed by scanning the real file before writing this
    /// (blank fields are just blank strings). </summary>
    public class PennRecord
    {
        [Name("Record URL")]
        public string RecordUrl { get; set; } = string.Empty;

        [Name("identifier")]
        public string Identifier { get; set; } = string.Empty;

        [Name("curatorialSection")]
        public string CuratorialSection { get; set; } = string.Empty;

        [Name("objectName")]
        public string ObjectName { get; set; } = string.Empty;

        [Name("title")]
        public string Title { get; set; } = string.Empty;

        [Name("creditLine")]
        public string CreditLine { get; set; } = string.Empty;

        [Name("description")]
        public string Description { get; set; } = string.Empty;

        [Name("placeName")]
        public string PlaceName { get; set; } = string.Empty;

        [Name("siteName")]
        public string SiteName { get; set; } = string.Empty;

        [Name("culture")]
        public string Culture { get; set; } = string.Empty;

        [Name("cultureArea")]
        public string CultureArea { get; set; } = string.Empty;

        [Name("locus")]
        public string Locus { get; set; } = string.Empty;

        [Name("period")]
        public string Period { get; set; } = string.Empty;

        [Name("material")]
        public string Material { get; set; } = string.Empty;

        [Name("technique")]
        public string Technique { get; set; } = string.Empty;

        [Name("creator")]
        public string Creator { get; set; } = string.Empty;

        [Name("iconography")]
        public string Iconography { get; set; } = string.Empty;

        [Name("iconographySubject")]
        public string IconographySubject { get; set; } = string.Empty;

        [Name("inscriptionMarkLanguage")]
        public string InscriptionMarkLanguage { get; set; } = string.Empty;

        [Name("dateMade")]
        public string DateMade { get; set; } = string.Empty;

        [Name("depth")]
        public string Depth { get; set; } = string.Empty;

        [Name("length")]
        public string Length { get; set; } = string.Empty;

        [Name("width")]
        public string Width { get; set; } = string.Empty;

        [Name("height")]
        public string Height { get; set; } = string.Empty;

        [Name("thickness")]
        public string Thickness { get; set; } = string.Empty;

        [Name("weight")]
        public string Weight { get; set; } = string.Empty;

        [Name("outsideDiameter")]
        public string OutsideDiameter { get; set; } = string.Empty;

        [Name("measurementUnit")]
        public string MeasurementUnit { get; set; } = string.Empty;

        [Name("irn")]
        public string Irn { get; set; } = string.Empty;

        [Name("image_urls")]
        public string ImageUrls { get; set; } = string.Empty;

        /// <summary> Confirmed against the live dataset before writing this: no Python-repr-style
        /// empty placeholder here (unlike Cleveland's "[]"/"{}") - blank just means blank. Kept as
        /// a named helper anyway, cheap insurance if a future re-pull ever changes that. </summary>
        public static bool IsEmpty(string? value) => string.IsNullOrWhiteSpace(value);

        /// <summary> Penn packs multiple values into one field using "," as the delimiter (not
        /// ";" like Cleveland) - e.g. creator: "Tuthmosis III,Tuthmosis IV". </summary>
        public static List<string> SplitMultiValue(string? raw)
        {
            if (IsEmpty(raw))
                return new List<string>();

            return raw!.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => v.Length > 0)
                .ToList();
        }

        public List<string> GetImageUrls()
        {
            if (IsEmpty(ImageUrls))
                return new List<string>();

            return ImageUrls.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(v => v.Length > 0)
                .ToList();
        }
    }
}
