using System.Security.Cryptography;
using System.Text;

namespace Crawler.Domain.Links;

public static class UrlHash
{
    /// <summary>
    /// SHA-256 of the normalized URL. Used for unique indexes because URLs can be longer than
    /// what a B-tree index entry allows.
    /// </summary>
    public static byte[] Of(Uri normalizedUrl) => SHA256.HashData(Encoding.UTF8.GetBytes(normalizedUrl.AbsoluteUri));
}
