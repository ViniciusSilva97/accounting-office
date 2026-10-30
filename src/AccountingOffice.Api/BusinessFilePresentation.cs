using AccountingOffice.Application.BusinessFiles;
using AccountingOffice.Domain.BusinessFiles;

namespace AccountingOffice.Api;

public static class BusinessFilePresentation
{
    public static bool HasSemanticPreview(BusinessFileSnapshot file) =>
        file.Status == BusinessFileStatus.Completed
        && (file.DetectedFormat is "NF-e" or "NFC-e"
                or "CT-e"
                or "MDF-e"
                or "AFD"
                or "AEJ"
                or "OFX"
                or "CNAB 240"
                or "NFS-e nacional"
                or "Evento de cancelamento NF-e"
                or "Cancelamento por substituição de NFC-e"
                or "Carta de Correção de NF-e"
                or "Confirmação da operação"
                or "Ciência da operação"
                or "Desconhecimento da operação"
                or "Operação não realizada"
            || file.DetectedFormat?.StartsWith(
                "Evento de NF-e ",
                StringComparison.Ordinal) == true);

    public static string FindingLabel(string code) => code switch
    {
        "NFE_DOCUMENT_IDENTIFIED" => "Documento fiscal",
        "NFE_ACCESS_KEY_IDENTIFIED" or "NFE_ACCESS_KEY_INVALID" => "Chave de acesso",
        "NFE_ISSUER_IDENTIFIED" => "Emitente",
        "NFE_RECIPIENT_IDENTIFIED" => "Destinatário",
        "NFE_TOTALS_IDENTIFIED" => "Totais",
        "NFE_PROTOCOL_IDENTIFIED" => "Protocolo",
        "NFE_STRUCTURAL_INSPECTION_COMPLETED" => "Verificação estrutural",
        "NFE_XSD_VALID" or "NFE_XSD_INVALID" or "NFE_XSD_WARNING" => "Validação XSD",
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
        "NFSE_DOCUMENT_IDENTIFIED" => "Documento de serviço",
        "NFSE_ACCESS_KEY_IDENTIFIED" or "NFSE_ACCESS_KEY_INVALID" => "Identificador nacional",
        "NFSE_PROVIDER_IDENTIFIED" => "Prestador",
        "NFSE_CUSTOMER_IDENTIFIED" => "Tomador",
        "NFSE_SERVICE_IDENTIFIED" => "Serviço",
        "NFSE_TOTALS_IDENTIFIED" => "Totais",
        "NFSE_STRUCTURAL_INSPECTION_COMPLETED" => "Verificação estrutural",
        "NFSE_XSD_VALID" or "NFSE_XSD_INVALID" or "NFSE_XSD_WARNING" => "Validação XSD",
        "NFSE_LAYOUT_UNSUPPORTED" => "Leiaute da NFS-e",
        "NFSE_INFO_MISSING" => "Estrutura da NFS-e incompleta",
        "CTE_DOCUMENT_IDENTIFIED" => "Conhecimento de transporte",
        "CTE_ACCESS_KEY_IDENTIFIED" or "CTE_ACCESS_KEY_INVALID" => "Chave de acesso",
        "CTE_ISSUER_IDENTIFIED" => "Emitente",
        "CTE_SENDER_IDENTIFIED" => "Remetente",
        "CTE_RECIPIENT_IDENTIFIED" => "Destinatário",
        "CTE_TOTALS_IDENTIFIED" => "Valores da prestação",
        "CTE_PROTOCOL_IDENTIFIED" => "Protocolo",
        "CTE_XSD_VALID" or "CTE_XSD_INVALID" or "CTE_XSD_WARNING" => "Validação XSD",
        "CTE_LAYOUT_UNSUPPORTED" => "Leiaute do CT-e",
        "CTE_MODEL_UNSUPPORTED" => "Modelo do CT-e",
        "CTE_STRUCTURAL_INSPECTION_COMPLETED" => "Verificação estrutural",
        "CTE_INFO_MISSING" => "Estrutura do CT-e incompleta",
        "MDFE_DOCUMENT_IDENTIFIED" => "Manifesto fiscal",
        "MDFE_ACCESS_KEY_IDENTIFIED" or "MDFE_ACCESS_KEY_INVALID" => "Chave de acesso",
        "MDFE_ISSUER_IDENTIFIED" => "Emitente",
        "MDFE_TOTALS_IDENTIFIED" => "Totais da carga",
        "MDFE_PROTOCOL_IDENTIFIED" => "Protocolo",
        "MDFE_LAYOUT_RECOGNIZED" or "MDFE_LAYOUT_UNSUPPORTED" => "Leiaute do MDF-e",
        "MDFE_XSD_VALID" or "MDFE_XSD_INVALID" or "MDFE_XSD_WARNING" => "Validação XSD",
        "MDFE_MODEL_UNSUPPORTED" => "Modelo do MDF-e",
        "MDFE_STRUCTURAL_INSPECTION_COMPLETED" => "Verificação estrutural",
        "MDFE_INFO_MISSING" => "Estrutura do MDF-e incompleta",
        "AFD_FILE_IDENTIFIED" => "Arquivo de ponto",
        "AFD_PERIOD_IDENTIFIED" => "Período",
        "AFD_RECORD_COUNTS" => "Registros",
        "AFD_NSR_ORDER_VALID" or "AFD_NSR_ORDER_INVALID" => "Ordem do NSR",
        "AFD_CRC_VALID" or "AFD_CRC_INVALID" => "Integridade CRC",
        "AFD_TRAILER_VALID" or "AFD_TRAILER_INVALID" => "Trailer",
        "AFD_SIGNATURE_DECLARED" or "AFD_SIGNATURE_MISSING" => "Assinatura digital",
        "AFD_STRUCTURE_VALID" or "AFD_STRUCTURE_INVALID" => "Estrutura AFD",
        "AFD_LINE_ENDING_INVALID" => "Terminação das linhas",
        "AFD_LAYOUT_UNSUPPORTED" => "Leiaute do AFD",
        "AFD_INSPECTION_COMPLETED" => "Limites da análise",
        "AEJ_FILE_IDENTIFIED" => "Arquivo de jornada",
        "AEJ_PERIOD_IDENTIFIED" => "Período",
        "AEJ_RECORD_COUNTS" => "Registros",
        "AEJ_TRAILER_VALID" or "AEJ_TRAILER_INVALID" => "Trailer",
        "AEJ_REFERENCES_VALID" or "AEJ_REFERENCES_INVALID" => "Referências internas",
        "AEJ_SENSITIVE_MARKINGS_SUMMARY" => "Marcações sensíveis",
        "AEJ_SIGNATURE_DECLARED" or "AEJ_SIGNATURE_INVALID" or "AEJ_SIGNATURE_MISSING" => "Assinatura digital",
        "AEJ_STRUCTURE_VALID" or "AEJ_STRUCTURE_INVALID" => "Estrutura AEJ",
        "AEJ_LINE_ENDING_INVALID" => "Terminação das linhas",
        "AEJ_LAYOUT_UNSUPPORTED" => "Leiaute do AEJ",
        "AEJ_INSPECTION_COMPLETED" => "Limites da análise",
        "OFX_FILE_IDENTIFIED" => "Extrato financeiro",
        "OFX_ACCOUNT_IDENTIFIED" => "Conta declarada",
        "OFX_PERIOD_IDENTIFIED" => "Período",
        "OFX_TRANSACTION_COUNTS" => "Lançamentos",
        "OFX_BALANCE_DECLARED" => "Saldo declarado",
        "OFX_FITID_VALID" or "OFX_FITID_DUPLICATED" => "Identificadores FITID",
        "OFX_STRUCTURE_VALID" or "OFX_STRUCTURE_INVALID" => "Estrutura OFX",
        "OFX_INSPECTION_COMPLETED" => "Limites da análise",
        "CNAB240_FILE_IDENTIFIED" => "Arquivo bancário",
        "CNAB240_COMPANY_IDENTIFIED" => "Empresa e conta",
        "CNAB240_GENERATION_IDENTIFIED" => "Geração do arquivo",
        "CNAB240_RECORD_COUNTS" => "Registros e lotes",
        "CNAB240_STRUCTURE_VALID" or "CNAB240_STRUCTURE_INVALID" => "Estrutura CNAB 240",
        "CNAB240_LINE_ENDING_WARNING" => "Terminação das linhas",
        "CNAB240_COLLECTION_RETURN_COUNTS" => "Retorno de cobrança",
        "CNAB240_COLLECTION_RETURN_VALUES" => "Valores declarados T/U",
        "CNAB240_COLLECTION_REMITTANCE_COUNTS" => "Remessa de cobrança",
        "CNAB240_COLLECTION_REMITTANCE_VALUES" => "Valores declarados P/Q",
        "CNAB240_INSPECTION_COMPLETED" => "Limites da análise",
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

    public static string HandlerLabel(string handlerName) => handlerName switch
    {
        "BusinessFileSafeReadHandler" => "Leitura segura do arquivo",
        "UnsupportedFormatHandler" => "Identificação de formato",
        _ => handlerName,
    };

    public static string RelationLabel(BusinessFileRelationKind kind) => kind switch
    {
        BusinessFileRelationKind.SourceDocument => "Documento fiscal relacionado",
        BusinessFileRelationKind.RelatedEvent => "Evento relacionado",
        _ => "Arquivo relacionado",
    };
}

