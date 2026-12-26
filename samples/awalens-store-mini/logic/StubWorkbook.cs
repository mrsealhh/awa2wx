using System;
namespace AwaLens.Core
{
    public enum WorkbookFormat { Csv, Tsv, Xlsx, Xls }
    public sealed class WorkbookImportException : Exception
    {
        public WorkbookImportException(string message) : base(message) { }
    }
    public static class LensWorkbook
    {
        public const int MaxBytes = 16 * 1024 * 1024;
        public static WorkbookFormat DetectFormat(byte[] bytes, string fileName) => WorkbookFormat.Csv;
        public static LensDataset Parse(byte[] bytes, string fileName, string datasetName = "x", string sourceLabel = "y", string sheetName = null) => throw new WorkbookImportException("stub");
    }
}
