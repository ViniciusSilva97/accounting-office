namespace AccountingOffice.Infrastructure.Search;

public static class BusinessFileSearchVocabulary
{
    public static string Category(string? format)
    {
        if (IsFiscal(format))
        {
            return "Arquivo fiscal";
        }

        if (StartsWith(format, "AFD") || StartsWith(format, "AEJ"))
        {
            return "Arquivo trabalhista";
        }

        if (string.Equals(format, "OFX", StringComparison.OrdinalIgnoreCase)
            || string.Equals(format, "CNAB 240", StringComparison.OrdinalIgnoreCase))
        {
            return "Arquivo financeiro";
        }

        return StartsWith(format, "XML:")
            ? "Arquivo estruturado"
            : "Arquivo empresarial";
    }

    public static string Keywords(string? format, string? layoutVersion)
    {
        var aliases = format switch
        {
            "NF-e" => "nota fiscal eletrônica documento fiscal mercadoria modelo 55 XML",
            "NFC-e" => "nota fiscal de consumidor eletrônica cupom fiscal modelo 65 XML",
            "CT-e" => "conhecimento de transporte eletrônico documento fiscal transporte modelo 57 XML",
            "MDF-e" => "manifesto eletrônico de documentos fiscais transporte carga modelo 58 XML",
            "NFS-e nacional" => "nota fiscal de serviço eletrônica padrão nacional serviços XML",
            "OFX" => "extrato bancário extrato de cartão movimentação financeira",
            "CNAB 240" => "arquivo bancário remessa retorno cobrança títulos banco",
            _ when StartsWith(format, "AFD") =>
                "arquivo fonte de dados controle de ponto registro eletrônico trabalhista",
            _ when StartsWith(format, "AEJ") =>
                "arquivo eletrônico de jornada controle de ponto trabalhista",
            _ when IsFiscalEvent(format) =>
                "evento fiscal nota fiscal eletrônica cancelamento correção manifestação XML",
            _ when StartsWith(format, "XML:") => "arquivo XML estruturado",
            _ => string.Empty,
        };

        var layout = string.IsNullOrWhiteSpace(layoutVersion)
            ? string.Empty
            : $"leiaute {layoutVersion.Trim()}";
        return string.Join(
            ' ',
            new[] { Category(format), aliases, layout }
                .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    private static bool IsFiscal(string? format) =>
        format is "NF-e" or "NFC-e" or "CT-e" or "MDF-e" or "NFS-e nacional"
        || IsFiscalEvent(format);

    private static bool IsFiscalEvent(string? format) =>
        format?.Contains("NF-e", StringComparison.OrdinalIgnoreCase) == true
        || format?.Contains("NFC-e", StringComparison.OrdinalIgnoreCase) == true
        || format is "Confirmação da operação"
            or "Ciência da operação"
            or "Desconhecimento da operação"
            or "Operação não realizada";

    private static bool StartsWith(string? value, string prefix) =>
        value?.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) == true;
}
