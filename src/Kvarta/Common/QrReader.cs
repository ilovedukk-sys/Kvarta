using System.Collections.Generic;
using ZXing;
using ZXing.Common;
using ZXing.QrCode;

namespace Kvarta.Common
{
    public static class QrReader
    {
        /// <summary>Returns the text of the QR code in a BGRA picture, or null when there is none.</summary>
        public static string Read(byte[] bgra, int width, int height)
        {
            var source = new RGBLuminanceSource(bgra, width, height, RGBLuminanceSource.BitmapFormat.BGRA32);
            var hints = new Dictionary<DecodeHintType, object> { { DecodeHintType.TRY_HARDER, true } };
            var result = new QRCodeReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints);
            return result == null ? null : result.Text;
        }
    }
}
