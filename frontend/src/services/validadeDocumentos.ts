export const DIAS_COMPROVANTE = 90;

const DOCUMENTOS_COM_DATA = ['identificacao:identidade', 'identificacao:endereco'];

function paraIso(data: Date): string {
  const mes = String(data.getMonth() + 1).padStart(2, '0');
  const dia = String(data.getDate()).padStart(2, '0');

  return `${data.getFullYear()}-${mes}-${dia}`;
}

export function dataDeHoje(): string {
  return paraIso(new Date());
}

export function formatarEmissao(iso: string): string {
  const [ano, mes, dia] = iso.split('-');

  return `${dia}/${mes}/${ano}`;
}

export function exigeData(etapa: string, documentoId: string): boolean {
  return DOCUMENTOS_COM_DATA.includes(`${etapa}:${documentoId}`);
}

export function dataPreenchida(emitidoEm?: string): boolean {
  return Boolean(emitidoEm) && Number(emitidoEm?.slice(0, 4)) >= 1900;
}

export function faltaData(
  etapa: string,
  documentoId: string,
  emitidoEm?: string
): boolean {
  return exigeData(etapa, documentoId) && !dataPreenchida(emitidoEm);
}

export function erroDeValidade(
  etapa: string,
  documentoId: string,
  emitidoEm?: string
): string {
  if (!exigeData(etapa, documentoId) || !emitidoEm || !dataPreenchida(emitidoEm)) {
    return '';
  }

  if (emitidoEm > dataDeHoje()) {
    return 'A data de emissão não pode ser no futuro.';
  }

  if (documentoId !== 'endereco') {
    return '';
  }

  const limite = new Date();
  limite.setDate(limite.getDate() - DIAS_COMPROVANTE);
  const limiteIso = paraIso(limite);

  if (emitidoEm >= limiteIso) {
    return '';
  }

  return `Comprovante com mais de ${DIAS_COMPROVANTE} dias. A data de emissão informada é ${formatarEmissao(emitidoEm)}. Envie uma conta emitida a partir de ${formatarEmissao(limiteIso)}.`;
}