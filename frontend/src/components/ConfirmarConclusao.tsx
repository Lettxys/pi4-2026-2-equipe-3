import { useEffect, useRef } from 'react';

import '../pages/EtapaConcluida.css';
import '../pages/EtapaConfirmacao.css';

interface ConfirmarConclusaoProps {
  numeroEtapa: number;
  numeroProxima: number;
  tituloProxima: string;
  editavel?: string;
  aoRevisar: () => void;
  aoConfirmar: () => void;
}

export default function ConfirmarConclusao({
  numeroEtapa,
  numeroProxima,
  tituloProxima,
  editavel = 'os documentos',
  aoRevisar,
  aoConfirmar,
}: ConfirmarConclusaoProps) {
  const botaoConfirmar = useRef<HTMLButtonElement | null>(null);

  useEffect(() => {
    botaoConfirmar.current?.focus();
  }, []);

  useEffect(() => {
    function aoTeclar(event: KeyboardEvent) {
      if (event.key === 'Escape') {
        aoRevisar();
      }
    }

    window.addEventListener('keydown', aoTeclar);

    return () => {
      window.removeEventListener('keydown', aoTeclar);
    };
  }, [aoRevisar]);

  return (
    <div className="etapa-concluida-overlay" onClick={aoRevisar}>
      <section
        className="etapa-confirmar-modal"
        role="dialog"
        aria-modal="true"
        aria-labelledby="etapa-confirmar-titulo"
        onClick={(event) => event.stopPropagation()}
      >
        <span className="etapa-confirmar-icone">
          <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
            <path
              d="m5 12.5 4.5 4.5L19 7.5"
              stroke="currentColor"
              strokeWidth="2.4"
              strokeLinecap="round"
              strokeLinejoin="round"
            />
          </svg>
        </span>

        <h2 id="etapa-confirmar-titulo">Concluir a etapa {numeroEtapa}?</h2>

        <p>
          Confira se não há nada para alterar. Ao concluir, a{' '}
          <strong>
            etapa {numeroProxima}
            {tituloProxima ? ` · ${tituloProxima}` : ''}
          </strong>{' '}
          será liberada. Você ainda poderá editar {editavel} depois.
        </p>

        <div className="etapa-confirmar-acoes">
          <button type="button" className="etapa-concluida-secundario" onClick={aoRevisar}>
            Revisar
          </button>

          <button
            ref={botaoConfirmar}
            type="button"
            className="etapa-concluida-primario"
            onClick={aoConfirmar}
          >
            Concluir etapa
          </button>
        </div>
      </section>
    </div>
  );
}