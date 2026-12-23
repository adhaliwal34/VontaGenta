using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace VontaGenta.ViewHelpers
{
    /// <summary>
    /// Keeps the status and error messages shown at the top of the page in TempData, so they survive a
    /// redirect. Each message is added to the ones already waiting to be shown, oldest first.
    /// </summary>
    public static class MessageHelpers
    {
        // Not "StatusMessage" and "ErrorMessage". The Identity pages store a single string under those keys.
        private const string StatusKey = "StatusMessages";
        private const string ErrorKey = "ErrorMessages";

        public static void AddStatusMessage(this ITempDataDictionary tempData, string? message) =>
            Add(tempData, StatusKey, message);

        public static void AddErrorMessage(this ITempDataDictionary tempData, string? message) =>
            Add(tempData, ErrorKey, message);

        /// <summary>
        /// The status messages, oldest first. Reading them means they aren't kept for the next request.
        /// </summary>
        public static IReadOnlyList<string> ReadStatusMessages(this ITempDataDictionary tempData) =>
            tempData[StatusKey] as string[] ?? [];

        /// <summary>
        /// The error messages, oldest first. Reading them means they aren't kept for the next request.
        /// </summary>
        public static IReadOnlyList<string> ReadErrorMessages(this ITempDataDictionary tempData) =>
            tempData[ErrorKey] as string[] ?? [];

        private static void Add(ITempDataDictionary tempData, string key, string? message)
        {
            // Services leave the status empty when an operation fails, and the error empty when it succeeds.
            if (string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            // TempData can only store simple types and arrays or lists of them.
            string[] existing = tempData.Peek(key) as string[] ?? [];
            tempData[key] = (string[])[.. existing, message];
        }
    }
}
