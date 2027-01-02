using System.IO.Compression;
using System.Text;

namespace Cowlook.Tests;

/// <summary>Reports in the forms that are on the way, with invented names.</summary>
internal static class DmarcSamples
{
    /// <summary>As RFC 9990 has it since May 2026.</summary>
    public const string Current = """
        <?xml version="1.0" encoding="UTF-8"?>
        <feedback xmlns="urn:ietf:params:xml:ns:dmarc-2.0">
          <version>1.0</version>
          <report_metadata>
            <org_name>Receiver Example</org_name><email>dmarc@receiver.example</email><report_id>2026-12-30.1</report_id>
            <date_range><begin>1798588800</begin><end>1798675199</end></date_range>
            <generator>reporter 3</generator>
          </report_metadata>
          <policy_published><domain>Example.ORG</domain><p>quarantine</p><np>reject</np><testing>n</testing><discovery_method>treewalk</discovery_method></policy_published>
          <record>
            <row><source_ip>192.0.2.10</source_ip><count>12</count><policy_evaluated><disposition>pass</disposition><dkim>pass</dkim><spf>pass</spf></policy_evaluated></row>
            <identifiers><header_from>example.org</header_from><envelope_from>example.org</envelope_from></identifiers>
            <auth_results>
              <dkim><domain>list.example</domain><selector>x</selector><result>pass</result></dkim>
              <dkim><domain>example.org</domain><selector>dkim</selector><result>pass</result></dkim>
              <spf><domain>example.org</domain><scope>mfrom</scope><result>pass</result></spf>
            </auth_results>
          </record>
          <record>
            <row><source_ip>2001:db8::7</source_ip><count>3</count><policy_evaluated><disposition>quarantine</disposition><dkim>fail</dkim><spf>fail</spf><reason><type>mailing_list</type><comment>x</comment></reason></policy_evaluated></row>
            <identifiers><header_from>example.org</header_from></identifiers>
            <auth_results><dkim><domain>example.org</domain><selector>dkim</selector><result>fail</result></dkim><spf><domain>list.example</domain><result>pass</result></spf></auth_results>
          </record>
        </feedback>
        """;

    /// <summary>As many still write it: no namespace, no selector, a percentage, and things nobody has specified.</summary>
    public const string Former = """
        <feedback>
          <report_metadata><org_name>old.example</org_name><email>noreply@old.example</email><extra_contact_info/><report_id>77</report_id><date_range><begin>1798588800.5</begin><end>1798675199</end></date_range></report_metadata>
          <policy_published><domain>example.org</domain><adkim>r</adkim><aspf>r</aspf><p>none</p><sp>none</sp><pct>50</pct></policy_published>
          <record>
            <row><source_ip>::ffff:198.51.100.4</source_ip><count>1</count><policy_evaluated><disposition>none</disposition><dkim>fail</dkim><spf>pass</spf></policy_evaluated></row>
            <identifiers><header_from>example.org.</header_from></identifiers>
            <auth_results><spf><domain>example.org</domain><result>pass</result></spf></auth_results>
          </record>
          <record><row><source_ip>not an address</source_ip><count>5</count></row></record>
          <record><row><source_ip>198.51.100.5</source_ip><count>-5</count></row></record>
        </feedback>
        """;

    public static MemoryStream Plain(string xml) => new(Encoding.UTF8.GetBytes(xml));

    public static MemoryStream GZip(string xml)
    {
        var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Optimal, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(xml));
        }

        packed.Position = 0;
        return packed;
    }

    public static MemoryStream Zip(string xml, string name = "old.example!example.org!1798588800!1798675199.xml")
    {
        var packed = new MemoryStream();
        using (var archive = new ZipArchive(packed, ZipArchiveMode.Create, leaveOpen: true))
        {
            using var entry = archive.CreateEntry(name).Open();
            entry.Write(Encoding.UTF8.GetBytes(xml));
        }

        packed.Position = 0;
        return packed;
    }
}
