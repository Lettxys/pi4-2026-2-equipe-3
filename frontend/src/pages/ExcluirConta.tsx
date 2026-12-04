import { useEffect, useState } from 'react';
import type { FormEvent } from 'react';

import './ExcluirConta.css';
import MensagemEstado from '../components/estados/MensagemEstado';
import { extrairMensagemDeErro } from '../services/api';

interface ExcluirContaProps {
  aberto: boolean;
  aoFechar: () => void;
  aoConfirmar: (senha: string) => void | Promise<void>;
}

export default function ExcluirConta({
  aberto,
  aoFechar,
  aoConfirmar,
}: ExcluirContaProps) {
  const [senha, setSenha] = useState('');
  const [mostrarSenha, setMostrarSenha] = useState(false);
  const [excluindo, setExcluindo] = useState(false);
  const [erro, setErro] = useState('');

  useEffect(() => {
    if (aberto) {
      setSenha('');
      setMostrarSenha(false);
      setErro('');
    }
  }, [aberto]);

  useEffect(() => {
    if (!aberto) return;
    const aoTeclar = (evento: KeyboardEvent) => {
      if (evento.key === 'Escape' && !excluindo) aoFechar();
    };
    document.addEventListener('keydown', aoTeclar);
    const overflowAnterior = document.body.style.overflow;
    document.body.style.overflow = 'hidden';
    return () => {
      document.removeEventListener('keydown', aoTeclar);
      document.body.style.overflow = overflowAnterior;
    };
  }, [aberto, aoFechar, excluindo]);

  if (!aberto) return null;

  const aoEnviar = async (evento: FormEvent) => {
    evento.preventDefault();
    if (!senha || excluindo) return;
    setErro('');
    setExcluindo(true);
    try {
      await aoConfirmar(senha);
    } catch (error: unknown) {
      setErro(extrairMensagemDeErro(error, 'Não foi possível excluir a conta.'));
    } finally {
      setExcluindo(false);
    }
  };

  return (
    <div
      className="excluir-overlay"
      onMouseDown={(evento) => {
        if (evento.target === evento.currentTarget && !excluindo) aoFechar();
      }}
    >
      <form
        className="excluir-modal"
        role="alertdialog"
        aria-modal="true"
        aria-labelledby="excluir-titulo"
        aria-describedby="excluir-descricao"
        onSubmit={aoEnviar}
        noValidate
      >
        <div className="excluir-icone">
          <span className="material-symbols-outlined">delete</span>
        </div>

        <h2 id="excluir-titulo">Excluir sua conta?</h2>
        <p id="excluir-descricao" className="excluir-descricao">
          Esta ação é <strong>permanente</strong>. Seus dados pessoais e documentos
          enviados serão apagados, conforme a LGPD. Seu progresso não poderá ser
          recuperado.
        </p>

        <div className="excluir-campo">
          <label htmlFor="excluir-senha">Para confirmar, digite sua senha</label>
          <div className="excluir-input">
            <input
              id="excluir-senha"
              type={mostrarSenha ? 'text' : 'password'}
              autoComplete="current-password"
              value={senha}
              disabled={excluindo}
              autoFocus
              onChange={(evento) => {
                setSenha(evento.target.value);
                setErro('');
              }}
            />
            <button
              type="button"
              className="excluir-olho"
              aria-label={mostrarSenha ? 'Ocultar senha' : 'Mostrar senha'}
              onClick={() => setMostrarSenha((atual) => !atual)}
              disabled={excluindo}
            >
              <span className="material-symbols-outlined">
                {mostrarSenha ? 'visibility_off' : 'visibility'}
              </span>
            </button>
          </div>
        </div>

        <MensagemEstado tipo="erro" mensagem={erro} />

        <div className="excluir-acoes">
          <button
            type="button"
            className="excluir-cancelar"
            onClick={aoFechar}
            disabled={excluindo}
          >
            Cancelar
          </button>
          <button
            type="submit"
            className="excluir-confirmar"
            disabled={!senha || excluindo}
          >
            {excluindo ? 'Excluindo...' : 'Excluir conta'}
          </button>
        </div>
      </form>
    </div>
  );
}
