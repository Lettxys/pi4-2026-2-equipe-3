import type { DocumentoSalvo } from './documentosSalvos';
import { montarPerfil } from './regrasPerfil';
import type { ChaveEtapaPerfil, EtapaPerfil, RespostasPerfil } from './regrasPerfil';
import { erroDeValidade, faltaData } from './validadeDocumentos';

export type SituacaoItem = 'conferido' | 'corrigir' | 'pendente';

export interface ItemDocumento {
  id: string;
  titulo: string;
  detalhe: string;
  situacao: SituacaoItem;
  erro: string;
  salvo?: DocumentoSalvo;
  observacao: string;
}

export interface GrupoDocumentos {
  chave: ChaveEtapaPerfil;
  numero: number;
  titulo: string;
  concluida: boolean;
  bloqueada: boolean;
  itens: ItemDocumento[];
}

interface Modelo {
  id: string;
  titulo: string;
  detalhe: string;
  semArquivo?: string;
  opcional?: boolean;
}

function modelosMedicos(
  respostas: RespostasPerfil,
  salvos: DocumentoSalvo[]
): Modelo[] {
  const reais = salvos.filter((doc) => doc.documentoId.startsWith('MEDICAL_REPORT_'));

  if (reais.length > 0) {
    return reais.map((doc) => ({
      id: doc.documentoId,
      titulo: doc.titulo,
      detalhe: 'Com CID',
    }));
  }

  const { categoria } = respostas;
  const modelos: Modelo[] = [
    {
      id: 'laudo',
      titulo: categoria === 'visual' ? 'Laudo oftalmológico' : 'Laudo médico',
      detalhe: 'Dentro da validade',
    },
  ];

  if (categoria === 'auditiva') {
    modelos.push({ id: 'audiograma', titulo: 'Audiograma', detalhe: 'Perda bilateral' });
  }

  if (categoria === 'intelectual' || categoria === 'autismo') {
    modelos.push({
      id: 'responsavel-legal',
      titulo: 'Documento do responsável legal',
      detalhe: 'Opcional',
      opcional: true,
    });
  }

  return modelos;
}

function modelosDaEtapa(
  etapa: EtapaPerfil,
  respostas: RespostasPerfil,
  salvos: DocumentoSalvo[]
): Modelo[] {
  switch (etapa.chave) {
    case 'identificacao':
      return [
        { id: 'identidade', titulo: 'Documento de identidade', detalhe: 'RG ou CNH' },
        { id: 'endereco', titulo: 'Comprovante de endereço', detalhe: 'Até 90 dias' },
        { id: 'cpf', titulo: 'CPF', detalhe: 'Situação regular' },
      ];
    case 'representante':
      return [
        {
          id: 'identidade-representante',
          titulo: 'Identidade do representante',
          detalhe: 'RG ou CNH',
        },
        {
          id: 'comprovante-representacao',
          titulo: 'Comprovante de representação',
          detalhe: 'Curatela, tutela, guarda ou procuração',
        },
      ];
    case 'documentos-medicos':
    case 'obter-laudo':
      return modelosMedicos(respostas, salvos);
    case 'minha-cnh':
      return [
        { id: 'cnh-beneficiario', titulo: 'CNH do beneficiário', detalhe: 'Válida' },
      ];
    case 'condutores':
      return Array.from({ length: etapa.cartoesCondutor ?? 1 }, (_, indice) => [
        {
          id: `condutor-${indice + 1}-rg`,
          titulo: `RG do condutor ${indice + 1}`,
          detalhe: 'Frente e verso',
        },
        {
          id: `condutor-${indice + 1}-cnh`,
          titulo: `CNH do condutor ${indice + 1}`,
          detalhe: 'Tipo B ou superior',
        },
      ]).flat();
    case 'comprovacao-perda':
      return [
        { id: 'boletim-ocorrencia', titulo: 'Boletim de ocorrência', detalhe: 'Veículo anterior' },
        { id: 'baixa-veiculo', titulo: 'Baixa do veículo', detalhe: 'Veículo anterior' },
      ];
    case 'renda':
      return [
        {
          id: 'declaracao-ir',
          titulo: 'Declaração do Imposto de Renda',
          detalhe: 'Dispensada se financiar',
          semArquivo: 'Dispensada',
        },
        {
          id: 'gov-br',
          titulo: 'Conta gov.br',
          detalhe: 'Bronze ou superior',
          semArquivo: 'Confirmada na etapa',
        },
      ];
    case 'veiculo':
      return [
        {
          id: 'modelo',
          titulo: 'Modelo 0 km',
          detalhe: 'Dentro dos requisitos',
          semArquivo: 'Informado na etapa',
        },
        {
          id: 'valor',
          titulo: 'Valor estimado',
          detalhe: 'Até R$ 200 mil',
          semArquivo: 'Informado na etapa',
        },
      ];
    default:
      return [];
  }
}

export function montarGrupos(
  respostas: RespostasPerfil,
  documentos: DocumentoSalvo[],
  concluidas: ChaveEtapaPerfil[]
): GrupoDocumentos[] {
  const etapas = montarPerfil(respostas).etapas.filter((etapa) => etapa.chave !== 'revisao');

  const equivalentes = (chave: ChaveEtapaPerfil): ChaveEtapaPerfil[] =>
    chave === 'obter-laudo' ? ['obter-laudo', 'documentos-medicos'] : [chave];

  const estaConcluida = (chave: ChaveEtapaPerfil) =>
    equivalentes(chave).some((item) => concluidas.includes(item));

  return etapas.map((etapa, indice) => {
    const chaves: string[] = equivalentes(etapa.chave);
    const salvos = documentos.filter((doc) => chaves.includes(doc.etapa));
    const concluida = estaConcluida(etapa.chave);

    const itens = modelosDaEtapa(etapa, respostas, salvos).flatMap((modelo): ItemDocumento[] => {
      const salvo = salvos.find((doc) => doc.documentoId === modelo.id);
      const base = {
        id: modelo.id,
        titulo: modelo.titulo,
        detalhe: modelo.detalhe,
        erro: '',
        observacao: '',
      };

      if (!salvo) {
        if (concluida && modelo.opcional) {
          return [];
        }

        const dispensado = concluida && Boolean(modelo.semArquivo);

        return [
          {
            ...base,
            situacao: dispensado ? 'conferido' : 'pendente',
            observacao: dispensado ? (modelo.semArquivo ?? '') : '',
          },
        ];
      }

      const erro = faltaData(salvo.etapa, salvo.documentoId, salvo.emitidoEm)
        ? 'Informe a data de emissão deste documento.'
        : erroDeValidade(salvo.etapa, salvo.documentoId, salvo.emitidoEm);

      return [{ ...base, salvo, erro, situacao: erro ? 'corrigir' : 'conferido' }];
    });

    return {
      chave: etapa.chave,
      numero: indice + 1,
      titulo: etapa.titulo,
      concluida,
      bloqueada:
        indice > 0 &&
        !concluida &&
        salvos.length === 0 &&
        !estaConcluida(etapas[indice - 1].chave),
      itens,
    };
  });
}