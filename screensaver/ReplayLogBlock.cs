using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;

namespace Znake
{
    // Framed, independently decompressible snapshot batches. Physical offsets
    // remain ordinary file offsets. All logical JSON records are preserved.
    internal static class ReplayLogBlock
    {
        internal const int MaxRawBytes = 256 * 1024;
        internal const int MaxRecords = 256;
        private const string Prefix = "{\"type\":\"block\",";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        [DataContract]
        private sealed class Envelope
        {
            [DataMember(Name="type")] public string Type = "";
            [DataMember(Name="codec")] public string Codec = "";
            [DataMember(Name="rawBytes")] public int RawBytes = 0;
            [DataMember(Name="records")] public int Records = 0;
            [DataMember(Name="sha256")] public string Hash = "";
            [DataMember(Name="data")] public string Data = "";
        }

        private static string Hash(byte[] bytes)
        {
            using (var sha=SHA256.Create())
                return Convert.ToBase64String(sha.ComputeHash(bytes));
        }

        internal static bool IsBlock(string line)
        { return line.StartsWith(Prefix, StringComparison.Ordinal); }

        internal static string Encode(byte[] raw, int records)
        {
            if (raw.Length == 0 || raw.Length > MaxRawBytes || records < 1 || records > MaxRecords)
                throw new ArgumentOutOfRangeException();
            byte[] compressed;
            using (var output = new MemoryStream())
            {
                using (var zip = new DeflateStream(output, CompressionLevel.Fastest, true))
                    zip.Write(raw, 0, raw.Length);
                compressed=output.ToArray();
            }
            return Prefix + "\"codec\":\"deflate-v1\",\"rawBytes\":" + raw.Length.ToString(CultureInfo.InvariantCulture) +
                ",\"records\":" + records.ToString(CultureInfo.InvariantCulture) +
                ",\"sha256\":\"" + Hash(raw) + "\",\"data\":\"" + Convert.ToBase64String(compressed) + "\"}";
        }

        internal static IEnumerable<string> Expand(string line)
        {
            if (!IsBlock(line)) { yield return line; yield break; }
            string[] records = Decode(line);
            foreach (string record in records) yield return record;
        }

        internal static string LastSnapshot(string line)
        {
            if (!IsBlock(line)) return line;
            string[] records=Decode(line);
            return records[records.Length-1];
        }

        private static string[] Decode(string line)
        {
            try
            {
                // Refuse oversized envelopes before allocating decoded payload.
                if (line.Length > MaxRawBytes*2) throw new InvalidDataException("Replay block envelope exceeds limit.");
                Envelope envelope;
                using (var stream=new MemoryStream(Utf8.GetBytes(line)))
                    envelope=(Envelope)new DataContractJsonSerializer(typeof(Envelope)).ReadObject(stream);
                if (envelope==null || envelope.Type!="block" || envelope.Codec!="deflate-v1" ||
                    envelope.RawBytes<1 || envelope.RawBytes>MaxRawBytes ||
                    envelope.Records<1 || envelope.Records>MaxRecords || envelope.Data==null)
                    throw new InvalidDataException("Invalid replay block header.");
                byte[] compressed=Convert.FromBase64String(envelope.Data);
                byte[] raw=new byte[envelope.RawBytes];
                using (var input=new MemoryStream(compressed))
                using (var zip=new DeflateStream(input,CompressionMode.Decompress))
                {
                    int offset=0;
                    while(offset<raw.Length)
                    {
                        int n=zip.Read(raw,offset,raw.Length-offset);
                        if(n==0) throw new InvalidDataException("Truncated replay block.");
                        offset+=n;
                    }
                    if(zip.ReadByte()!=-1) throw new InvalidDataException("Replay block exceeds declared size.");
                }
                if (!String.Equals(Hash(raw),envelope.Hash,StringComparison.Ordinal))
                    throw new InvalidDataException("Replay block checksum mismatch.");
                string text=Utf8.GetString(raw);
                string[] lines=text.Split(new[]{'\n'});
                if(lines.Length!=envelope.Records+1 || lines[lines.Length-1]!="")
                    throw new InvalidDataException("Replay block record count mismatch.");
                Array.Resize(ref lines,lines.Length-1);
                for(int i=0;i<lines.Length;i++)
                {
                    lines[i]=lines[i].TrimEnd('\r');
                    if(!lines[i].Contains("\"type\":\"snapshot\""))
                        throw new InvalidDataException("Replay block contains a non-snapshot record.");
                }
                return lines;
            }
            catch(Exception e)
            {
                if(e is InvalidDataException) throw;
                if(e is SerializationException || e is FormatException || e is ArgumentException || e is IOException)
                    throw new InvalidDataException("Invalid compressed replay block.",e);
                throw;
            }
        }

        internal static IEnumerable<string> ReadLines(string path)
        {
            using(var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(file,Utf8))
            {
                string line;
                while((line=reader.ReadLine())!=null)
                    foreach(string record in Expand(line)) yield return record;
            }
        }
    }
}
