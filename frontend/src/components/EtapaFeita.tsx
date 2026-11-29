import '../pages/EtapaConcluida.css';
import '../pages/EtapaConfirmacao.css';

interface EtapaFeitaProps {
  numeroEtapa: number;
  numeroProxima: number;
  aoAvancar: () => void;
}

export default function EtapaFeita({
  numeroEtapa,
  numeroProxima,
  aoAvancar,
}: EtapaFeitaProps) {
  return (
    <>
      <div className="etapa-feita" role="status">
        <svg viewBox="0 0 24 24" fill="none" aria-hidden="true">
          <path
            d="M12 21a9 9 0 1 0 0-18 9 9 0 0 0 0 18ZM8 12.5l3 3 5-6"
            stroke="currentColor"
            strokeWidth="1.8"
            strokeLinecap="round"
            strokeLinejoin="round"
          />
        </svg>
        Etapa {numeroEtapa} concluída
      </div>

      <button type="button" className="etapa-concluida-primario etapa-ir" onClick={aoAvancar}>
        Ir para a etapa {numeroProxima}
      </button>
    </>
  );
}