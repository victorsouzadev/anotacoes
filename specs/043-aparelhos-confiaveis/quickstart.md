# Quickstart: validar os aparelhos confiáveis

Contrato em [contracts/api.md](contracts/api.md); dados em [data-model.md](data-model.md).

## Automático

```bash
cd backend && dotnet test Notas.Api.Tests --filter Aparelhos
DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1 dotnet test Notas.Api.Tests
cd ../frontend && npx ng test --watch=false
cd ../pacotes/grafite-ui && npm test
```

## Na mão (ambiente local ou produção)

1. **Entrar uma vez**: entre no hub. Em Configurações → Aparelhos aparece "Chrome no Windows" (ou parecido), marcado como "este aparelho".
2. **Sessão derrubada**: no DevTools, apague `notas.accessToken` e `notas.refreshToken` do localStorage e recarregue. O hub abre sem pedir senha.
3. **Plug-in direto**: repita o passo 2 e abra `/dieta/` (ou outro plug-in). A tela carrega sem ir para o login.
4. **Segundo aparelho**: entre pelo celular. A lista mostra os dois; renomeie um e confira no outro.
5. **Revogar**: do computador, revogue o celular. No celular, em até 15 minutos, o hub volta para o login e não entra sem senha.
6. **Sair**: clique em "Sair" e reabra o hub: pede senha. O aparelho sumiu da lista.
7. **App antigo**: um app Android já instalado continua sincronizando, sem aparecer na lista.
