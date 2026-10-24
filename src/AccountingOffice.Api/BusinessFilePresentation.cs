using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Api;

public static class BusinessFilePresentation
{
    public static string FindingLabel(string code) => code switch
    {
        "NFE_DOCUMENT_IDENTIFIED" => "Documento fiscal",
        "NFE_ACCESS_KEY_IDENTIFIED" or "NFE_ACCESS_KEY_INVALID" => "Chave de acesso",
        "NFE_ISSUER_IDENTIFIED" => "Emitente",
        "NFE_RECIPIENT_IDENTIFIED" => "Destinatário",
        "NFE_TOTALS_IDENTIFIED" => "Totais",
        "NFE_PROTOCOL_IDENTIFIED" => "Protocolo",
        "NFE_STRUCTURAL_INSPECTION_COMPLETED" => "Verificação estrutural",
        "NFE_LAYOUT_UNSUPPORTED" => "Leiaute não suportado",
        "NFE_MODEL_UNKNOWN" => "Modelo não reconhecido",
        "NFE_INFO_MISSING" => "Estrutura incompleta",
        "NFE_EVENT_IDENTIFIED" => "Evento fiscal",
        "NFE_EVENT_ACCESS_KEY_IDENTIFIED" or "NFE_EVENT_ACCESS_KEY_INVALID" => "NF-e relacionada",
        "NFE_EVENT_AUTHOR_IDENTIFIED" => "Autor do evento",
        "NFE_EVENT_REASON_PRESENT" => "Justificativa",
        "NFE_EVENT_RESPONSE_IDENTIFIED" => "Retorno do evento",
        "NFE_EVENT_STRUCTURAL_INSPECTION_COMPLETED" => "Verificação estrutural",
        "NFE_EVENT_LAYOUT_UNSUPPORTED" => "Leiaute do evento",
        "NFE_EVENT_INFO_MISSING" => "Estrutura do evento incompleta",
        "XML_STRUCTURE_VALID" => "Estrutura XML",
        _ => "Resultado técnico",
    };

    public static string SeverityLabel(BusinessFileFindingSeverity severity) => severity switch
    {
        BusinessFileFindingSeverity.Error => "Erro",
        BusinessFileFindingSeverity.Warning => "Aviso",
        BusinessFileFindingSeverity.Information => "Informação",
        BusinessFileFindingSeverity.Divergence => "Divergência",
        BusinessFileFindingSeverity.SuggestedCorrection => "Sugestão",
        _ => severity.ToString(),
    };
}

