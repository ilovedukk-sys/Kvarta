using System;
using System.Globalization;
using Kvarta.Core.Net;
using Newtonsoft.Json.Linq;

namespace Kvarta.Core.Api
{
    public enum ApiError
    {
        Other,
        PremiumRequired,
        NoActiveDevice,
        NotAllowed,
        NotFound,
        TooManyRequests,
        ServerTrouble
    }

    public sealed class ApiException : Exception
    {
        public ApiException(ApiError error, int status, string message, TimeSpan retryAfter) : base(message)
        {
            Error = error;
            Status = status;
            RetryAfter = retryAfter;
        }

        public ApiError Error { get; private set; }
        public int Status { get; private set; }

        /// <summary>How long Spotify asked to wait. Zero when it did not say.</summary>
        public TimeSpan RetryAfter { get; private set; }

        public static ApiException From(HttpResponse response)
        {
            string message = null;
            string reason = null;
            try
            {
                var error = JObject.Parse(response.Text)["error"] as JObject;
                if (error != null)
                {
                    message = (string)error["message"];
                    reason = (string)error["reason"];
                }
            }
            catch (Exception)
            {
                // Gateways answer with plain text or HTML.
            }

            int seconds;
            int.TryParse(response.Header("Retry-After"), NumberStyles.None, CultureInfo.InvariantCulture, out seconds);
            return new ApiException(Classify(response.Status, reason), response.Status,
                message ?? "HTTP " + response.Status, TimeSpan.FromSeconds(seconds));
        }

        private static ApiError Classify(int status, string reason)
        {
            if (reason == "PREMIUM_REQUIRED") return ApiError.PremiumRequired;
            if (reason == "NO_ACTIVE_DEVICE") return ApiError.NoActiveDevice;
            if (status == 403) return ApiError.NotAllowed;
            if (status == 404) return ApiError.NotFound;
            if (status == 429) return ApiError.TooManyRequests;
            return status >= 500 ? ApiError.ServerTrouble : ApiError.Other;
        }
    }
}
