using System;
using System.Collections.Generic;
using System.Text;

namespace Kvarta.Core.Net
{
    public sealed class HttpRequest
    {
        public HttpRequest(string method, Uri uri)
        {
            Method = method;
            Uri = uri;
            Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        public string Method { get; private set; }
        public Uri Uri { get; private set; }
        public IDictionary<string, string> Headers { get; private set; }
        public byte[] Body { get; set; }

        public void SetBody(string text, string contentType)
        {
            Body = Encoding.UTF8.GetBytes(text);
            Headers["Content-Type"] = contentType;
        }

        /// <summary>POST /me/player/next must never be repeated silently: the user would skip two tracks.</summary>
        internal bool CanRepeat
        {
            get { return Method != "POST"; }
        }
    }

    public sealed class HttpResponse
    {
        public HttpResponse(int status, IDictionary<string, string> headers, byte[] body)
        {
            Status = status;
            Headers = headers;
            Body = body ?? new byte[0];
        }

        public int Status { get; private set; }
        public IDictionary<string, string> Headers { get; private set; }
        public byte[] Body { get; private set; }

        public bool IsSuccess
        {
            get { return Status >= 200 && Status < 300; }
        }

        public string Text
        {
            get { return Encoding.UTF8.GetString(Body, 0, Body.Length); }
        }

        public string Header(string name)
        {
            string value;
            return Headers.TryGetValue(name, out value) ? value : null;
        }
    }
}
