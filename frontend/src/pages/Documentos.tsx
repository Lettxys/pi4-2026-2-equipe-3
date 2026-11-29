import { useEffect, useState } from 'react';

import PainelLayout from '../components/PainelLayout';
import type { DestinoMenu } from '../components/PainelLayout';
import { listarDocumentos } from '../services/documentosSalvos';
import type { DocumentoSalvo } from '../services/documentosSalvos';
import { baixarArquivo, gerarDossieZip } from '../services/dossie';
import { montarGrupos } from '../services/listaDocumentos';
import type {
  GrupoDocumentos,
  ItemDocumento,
  SituacaoItem,
} from '../services/listaDocumentos';
import { lerEtapasConcluidas } from '../services/progressoEtapas';
import type { ChaveEtapaPerfil } from '../services/regrasPerfil';
import { lerRespostasAtivas } from '../services/respostasPerfil';
import { formatarEmissao } from '../services/validadeDocumentos';

import './Documentos.css';
import './DocumentosLista.css';

interface DocumentosProps {
  aoSair: () => void | Promise<void>;
  aoNavegar?: (destino: DestinoMenu) => void;
  irParaEtapa: () => void;
  abrirEtapa: (chave?: ChaveEtapaPerfil) => void;
}

type Filtro = 'todos' | SituacaoItem;

const FILTROS: { valor: Filtro; texto: string }[] = [
  { valor: 'todos', texto: 'Todos' },
  { valor: 'conferido', texto: 'Conferidos' },
  { valor: 'corrigir', texto: 'Precisa corrigir' },
  { valor: 'pendente', texto: 'Pendentes' },
];

const ROTULO_SITUACAO: Record<SituacaoItem, string> = {
  conferido: '✓ Conferido',
  corrigir: 'Precisa corrigir',
  pendente: 'Pendente',
};

function Icone({ caminho }: { caminho: string }) {
  return (
    <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
      <path
        d={caminho}
        stroke="currentColor"
        strokeWidth="1.8"
        strokeLinecap="round"
        strokeLinejoin="round"
      />
    </svg>
  );
}

const SETA = 'M4 12h16M14 6l6 6-6 6';
const BAIXAR = 'M12 4v11m0 0-4-4m4 4 4-4M5 20h14';
const CADEADO = 'M6 11h12v9H6zM8.5 11V8a3.5 3.5 0 0 1 7 0v3';
const ALERTA = 'M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18ZM12 8v5M12 16v.01';
const PASTA = 'M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V7ZM9 13h6';

function formatarTamanho(bytes: number): string {
  if (bytes >= 1024 * 1024) {
    return `${(bytes / (1024 * 1024)).toFixed(1).replace('.', ',')} MB`;
  }

  return `${Math.max(1, Math.round(bytes / 1024))} KB`;
}

function formatarEnvio(iso: string): string {
  const data = new Date(iso);

  return Number.isNaN(data.getTime())
    ? ''
    : data.toLocaleDateString('pt-BR', { day: '2-digit', month: '2-digit' });
}

function extensao(nome?: string): string {
  return nome?.split('.').pop()?.toUpperCase().slice(0, 4) ?? '—';
}

function verDocumento(documento: DocumentoSalvo) {
  const endereco = URL.createObjectURL(documento.arquivo);
  window.open(endereco, '_blank', 'noopener');
}

export default function Documentos({
  aoSair,
  aoNavegar,
  irParaEtapa,
  abrirEtapa,
}: DocumentosProps) {
  const [documentos, setDocumentos] = useState<DocumentoSalvo[] | null>(null);
  const [respostas] = useState(lerRespostasAtivas);
  const [concluidas] = useState(lerEtapasConcluidas);
  const [filtro, setFiltro] = useState<Filtro>('todos');
  const [busca, setBusca] = useState('');
  const [alternados, setAlternados] = useState<Record<string, boolean>>({});
  const [baixando, setBaixando] = useState(false);
  const [erroZip, setErroZip] = useState('');

  useEffect(() => {
    let ativo = true;

    void listarDocumentos().then((lista) => {
      if (ativo) {
        setDocumentos(lista);
      }
    });

    return () => {
      ativo = false;
    };
  }, []);

  const grupos = montarGrupos(respostas ?? {}, documentos ?? [], concluidas);
  const itens = grupos.flatMap((grupo) => grupo.itens);
  const contar = (valor: Filtro) =>
    valor === 'todos' ? itens.length : itens.filter((item) => item.situacao === valor).length;
  const paraBaixar = itens.filter((item) => item.salvo && item.situacao === 'conferido').length;
  const termo = busca.trim().toLowerCase();
  const filtrando = filtro !== 'todos' || termo !== '';

  const visiveis = grupos
    .map((grupo) => ({
      grupo,
      itens: grupo.itens.filter(
        (item) =>
          (filtro === 'todos' || item.situacao === filtro) &&
          `${item.titulo} ${item.salvo?.nome ?? ''}`.toLowerCase().includes(termo)
      ),
    }))
    .filter((entrada) => !filtrando || entrada.itens.length > 0);

  const grupoInicial =
    grupos.find((grupo) => grupo.itens.some((item) => item.situacao === 'corrigir')) ??
    grupos.find((grupo) => !grupo.concluida);

  async function baixarConferidos() {
    setBaixando(true);
    setErroZip('');

    try {
      const blob = await gerarDossieZip(
        grupos
          .map((grupo) => ({
            numero: grupo.numero,
            titulo: grupo.titulo,
            documentos: grupo.itens.flatMap((item) =>
              item.salvo && item.situacao === 'conferido' ? [item.salvo] : []
            ),
          }))
          .filter((grupo) => grupo.documentos.length > 0)
      );

      baixarArquivo(blob, 'documentos-conferidos.zip');
    } catch {
      setErroZip('Não foi possível gerar o .zip. Tente novamente.');
    } finally {
      setBaixando(false);
    }
  }

  function renderizarLinha(grupo: GrupoDocumentos, item: ItemDocumento) {
    const { salvo } = item;

    return (
      <li key={item.id} className={`documentos-linha ${item.situacao}`}>
        <span className="documentos-tipo">{extensao(salvo?.nome)}</span>

        <div className="documentos-celula">
          <strong>{item.titulo}</strong>
          <span>{item.detalhe}</span>
        </div>

        <div className="documentos-celula">
          <strong>{salvo?.nome ?? (item.observacao || '—')}</strong>
          {salvo && (
            <span>
              {formatarTamanho(salvo.tamanho)} · enviado em {formatarEnvio(salvo.enviadoEm)}
            </span>
          )}
        </div>

        <div className="documentos-data">
          {salvo?.emitidoEm ? (
            <>
              Emitido em
              <br />
              {formatarEmissao(salvo.emitidoEm)}
            </>
          ) : (
            '—'
          )}
        </div>

        <div>
          <span className={`documentos-selo ${item.situacao}`}>
            {ROTULO_SITUACAO[item.situacao]}
          </span>
        </div>

        <div className="documentos-acoes">
          {item.situacao === 'corrigir' && (
            <button
              type="button"
              className="documentos-corrigir"
              onClick={() => abrirEtapa(grupo.chave)}
            >
              Corrigir na etapa
              <Icone caminho={SETA} />
            </button>
          )}

          {item.situacao === 'conferido' && salvo && (
            <>
              <button type="button" onClick={() => verDocumento(salvo)}>
                Ver
              </button>
              <button type="button" onClick={() => abrirEtapa(grupo.chave)}>
                Substituir
              </button>
            </>
          )}

          {item.situacao === 'pendente' && !grupo.bloqueada && (
            <button type="button" onClick={() => abrirEtapa(grupo.chave)}>
              Enviar
            </button>
          )}
        </div>

        {item.erro && (
          <p className="documentos-erro">
            <Icone caminho={ALERTA} />
            {item.erro}
          </p>
        )}
      </li>
    );
  }

  const vazio = documentos !== null && documentos.length === 0 && concluidas.length === 0;

  return (
    <PainelLayout
      aoSair={aoSair}
      aoNavegar={aoNavegar}
      itemAtivo="documentos"
      caminho={['Visão geral', 'Documentos']}
    >
      <main className="documentos-content">
        <h1>Documentos</h1>

        <p className="documentos-subtitulo">
          Todos os arquivos enviados nas etapas, organizados e com a situação de cada um.
        </p>

        {documentos === null && (
          <p className="documentos-subtitulo">Carregando seus documentos...</p>
        )}

        {vazio && (
          <section className="documentos-vazio">
            <div className="documentos-vazio-icone">
              <Icone caminho={PASTA} />
            </div>

            <h2>Nenhum documento enviado ainda</h2>

            <p>
              Os arquivos que você enviar nas etapas aparecem aqui, organizados
              por etapa e com a situação de cada um.
            </p>

            <button type="button" onClick={irParaEtapa}>
              Ir para a etapa 1
              <Icone caminho={SETA} />
            </button>
          </section>
        )}

        {documentos !== null && !vazio && (
          <>
            <div className="documentos-resumo">
              <div>
                <strong>{contar('conferido')}</strong>
                <span>
                  concluídos
                  <br />
                  de {itens.length} documentos
                </span>
              </div>
              <div className="conferido">
                <strong>{contar('conferido')}</strong>
                <span>conferidos</span>
              </div>
              <div className={contar('corrigir') > 0 ? 'corrigir alerta' : 'corrigir'}>
                <strong>{contar('corrigir')}</strong>
                <span>precisa corrigir</span>
              </div>
              <div className="pendente">
                <strong>{contar('pendente')}</strong>
                <span>pendentes</span>
              </div>
            </div>

            <div className="documentos-barra">
              <div className="documentos-filtros">
                {FILTROS.map((opcao) => (
                  <button
                    key={opcao.valor}
                    type="button"
                    className={filtro === opcao.valor ? 'ativo' : ''}
                    aria-pressed={filtro === opcao.valor}
                    onClick={() => setFiltro(opcao.valor)}
                  >
                    {opcao.texto} ({contar(opcao.valor)})
                  </button>
                ))}
              </div>

              <input
                type="search"
                className="documentos-busca"
                placeholder="Buscar documento..."
                aria-label="Buscar documento"
                value={busca}
                onChange={(event) => setBusca(event.target.value)}
              />

              <button
                type="button"
                className="documentos-zip"
                disabled={paraBaixar === 0 || baixando}
                onClick={() => void baixarConferidos()}
              >
                <Icone caminho={BAIXAR} />
                {baixando ? 'Gerando .zip...' : 'Baixar conferidos (.zip)'}
              </button>
            </div>

            {erroZip && (
              <p className="documentos-aviso" role="alert">
                {erroZip}
              </p>
            )}

            {visiveis.length === 0 && (
              <p className="documentos-aviso">Nenhum documento encontrado.</p>
            )}

            {visiveis.map(({ grupo, itens: linhas }) => {
              const aberto =
                filtrando || (alternados[grupo.chave] ?? grupo.chave === grupoInicial?.chave);
              const conferidos = grupo.itens.filter((item) => item.situacao === 'conferido').length;
              const total = grupo.itens.length;

              return (
                <section key={grupo.chave} className="documentos-grupo">
                  <button
                    type="button"
                    className="documentos-grupo-topo"
                    aria-expanded={aberto}
                    onClick={() =>
                      setAlternados((atual) => ({ ...atual, [grupo.chave]: !aberto }))
                    }
                  >
                    <span className={`documentos-numero${grupo.bloqueada ? ' bloqueado' : ''}`}>
                      {grupo.numero}
                    </span>
                    <strong>{grupo.titulo}</strong>
                    <small>
                      {conferidos} de {total}
                      {grupo.bloqueada ? '' : ' conferidos'}
                    </small>

                    {grupo.bloqueada ? (
                      <span className="documentos-bloqueio">
                        <Icone caminho={CADEADO} />
                        Libera ao concluir a etapa {grupo.numero - 1}
                      </span>
                    ) : (
                      <span className="documentos-progresso">
                        <span style={{ width: `${total ? (conferidos / total) * 100 : 0}%` }} />
                      </span>
                    )}

                    <span className={`documentos-chevron${aberto ? ' aberto' : ''}`}>
                      <Icone caminho="m6 9 6 6 6-6" />
                    </span>
                  </button>

                  {aberto && (
                    <div className="documentos-tabela">
                      <div className="documentos-cabecalho" aria-hidden="true">
                        <span />
                        <span>Documento</span>
                        <span>Arquivo</span>
                        <span>Data</span>
                        <span>Situação</span>
                        <span>Ações</span>
                      </div>

                      <ul>{linhas.map((item) => renderizarLinha(grupo, item))}</ul>
                    </div>
                  )}
                </section>
              );
            })}
          </>
        )}
      </main>
    </PainelLayout>
  );
}