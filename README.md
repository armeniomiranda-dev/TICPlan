# AppTIC

Aplicação ASP.NET Core MVC (.NET 10) para registar o planeamento de circulações no TIC, segundo o modelo da folha
`template_planeamento_simplificado_vazio.xlsx`, e guardar feeds GTFS com registo de atividade por login.

## Stack

- .NET 10, ASP.NET Core MVC, ASP.NET Core Identity (perfis `Admin` e `Utilizador`)
- PostgreSQL 18 via EF Core + Npgsql (tabelas e colunas em snake_case)
- Bootstrap 5.3 + Bootstrap Icons (layout), Syncfusion EJ2 (grelhas, dropdowns, datas, horas, checkboxes), FullCalendar 6 (calendários)

## Modelo de dados (folhas do Excel)

| Folha | Entidade | Notas |
|---|---|---|
| info_operador | `Operador` | NIF único por login, alvará e validade, âmbito (nacional/internacional/nac-int) |
| paragens | `Paragem` | código único por login, latitude/longitude (aceita `.` ou `,`) |
| circulações | `Circulacao` | operador, linha, autorização, declaração de capacidade, ID viagem (único por login), origem/destino, chegada/partida no TIC, tempo de embarque |
| calendário | `CirculacaoDia` | um registo por dia em que a circulação se realiza (ausência = não), com o `Horario` desse dia |
| percursos | `PercursoParagem` | sequência ordenada de paragens por horário |

Calendários e feriados: `Calendario` (com `CalendarioFeriado`, `CalendarioExcecao` e `CalendarioHorario`), `FeriadoTipo` e `Feriado`.

Além disso: `GtfsFeed` (ficheiro .zip, SHA-256, estado de validação, contagens, datas do feed_info) e `RegistoAtividade`
(log de sessões, GTFS, alterações de dados e administração).

## Diagramas

Só com os campos principais. Ficam de fora `Feriado`, `FeriadoTipo`, `CalendarioFeriado`, `CalendarioExcecao`,
`DeclaracaoCirculacao`, `RegistoAtividade`, `ConfiguracaoTerminal`, a origem/destino das circulações e o dono dos registos (`OwnerId`).

### Entidades do planeamento

```mermaid
erDiagram
  Operador |o--o{ Operador : "grupo"
  Operador ||--o{ PlanoOperacao : "titular"
  Operador ||--o{ Circulacao : "realiza"
  Operador |o--o{ GtfsFeed : "fornece"
  GtfsFeed |o--o{ Importacao : "origina"
  PlanoOperacao |o--o{ Importacao : "recebe"
  PlanoOperacao |o--o{ Circulacao : "agrupa"
  Importacao |o--o{ Circulacao : "cria"
  Circulacao ||--o{ Horario : "tem"
  Circulacao ||--o{ CirculacaoDia : "realiza-se em"
  Horario ||--o{ CirculacaoDia : "usado no dia"
  Horario ||--o{ PercursoParagem : "percurso"
  Paragem ||--o{ PercursoParagem : "sequência"
  Horario ||--o{ CalendarioHorario : "ligado a"
  Calendario ||--o{ CalendarioHorario : "aplica-se a"
  Operador {
    int Id PK
    string Designacao
    int GrupoId FK
  }
  PlanoOperacao {
    int Id PK
    int Ano
    int OperadorId FK
    int Numero
    enum Estado
  }
  GtfsFeed {
    int Id PK
    int OperadorId FK
    enum Estado
  }
  Importacao {
    int Id PK
    enum Origem
    enum Estado
    int PlanoOperacaoId FK
  }
  Circulacao {
    int Id PK
    string ViagemId
    string IdTic
    int OperadorId FK
    int PlanoOperacaoId FK
  }
  Horario {
    int Id PK
    string Codigo
    time Chegada
    time Partida
    string TripId
  }
  CirculacaoDia {
    int CirculacaoId PK
    date Data PK
    int HorarioId FK
  }
  PercursoParagem {
    int HorarioId PK
    int Sequencia PK
    int ParagemId FK
  }
  Paragem {
    int Id PK
    string Codigo
    string Nome
  }
  Calendario {
    int Id PK
    enum Recorrencia
    int OperadorId FK
  }
  CalendarioHorario {
    int Id PK
    date De
    date Ate
  }
```

### Pedidos, declarações e operação diária

`Viatura` não tem chave estrangeira: liga-se ao plano do dia e às estadias pela matrícula.

```mermaid
erDiagram
  Viatura {
    int Id PK
    string Matricula
    string OperadorNome
    bool Autorizada
  }
  Operador |o--o{ ApplicationUser : "tem utilizadores"
  Operador ||--o{ PedidoAlteracao : "do operador"
  Operador |o--o{ Declaracao : "titular"
  ApplicationUser ||--o{ PedidoAlteracao : "submete"
  Circulacao |o--o{ PedidoAlteracao : "alvo"
  Horario |o--o{ PedidoAlteracao : "horário pedido"
  PedidoAlteracao ||--o{ PedidoDia : "dias pedidos"
  Declaracao |o--o{ Circulacao : "declara"
  Declaracao ||--o{ DeclaracaoVersao : "versões"
  Declaracao |o--o| Declaracao : "renova"
  Circulacao ||--o{ PlanoViatura : "viaturas do dia"
  Circulacao |o--o{ EstadiaServico : "serviço"
  EstadiaTerminal ||--o{ EstadiaServico : "serviços"
  ApplicationUser {
    string Id PK
    string NomeCompleto
    int OperadorId FK
  }
  PedidoAlteracao {
    int Id PK
    enum Tipo
    enum Estado
    bool Aplicado
    int CirculacaoId FK
    int HorarioId FK
  }
  PedidoDia {
    int PedidoId PK
    date Data PK
    bool Retirar
  }
  Declaracao {
    int Id PK
    int Ano
    int Numero
    int Versao
    int AnteriorId FK
  }
  DeclaracaoVersao {
    int Id PK
    int Versao
    string Motivo
  }
  PlanoViatura {
    int Id PK
    date Data
    int CirculacaoId FK
    string Matricula
  }
  EstadiaTerminal {
    int Id PK
    string Matricula
    int EntradaMinutos
    int SaidaMinutos
    int Cais
    decimal Tarifa
  }
  EstadiaServico {
    int Id PK
    int EstadiaId FK
    int CirculacaoId FK
    enum Modo
  }
```

### Workflow

```mermaid
flowchart TD
  subgraph planeamento [Planeamento]
    gtfs["Feed GTFS<br/>Validado e filtrado"] --> importacao["Importação<br/>Lote numerado, repetível"]
    excel["Folha Excel<br/>Rever e aplicar"] --> importacao
    manual["Registo direto<br/>Só pelo Admin"] --> circulacao["Circulação<br/>Horários, calendários e dias"]
    importacao --> circulacao
    pedido["Pedido do operador<br/>Circulação, horário, horas ou dias"] --> decisao{"Admin decide<br/>Verifica encaixe"}
    decisao -->|Aceite| circulacao
    decisao -->|Rejeitado| rejeitado["Rejeitado<br/>Com resposta"]
    circulacao --> plano["Plano em vigor<br/>Um por titular e ano"]
    circulacao --> declaracao["Declaração<br/>Versionada, ano.número.versão"]
  end
  subgraph operacao [Operação no terminal]
    planoDia["Plano do dia<br/>Matrículas e cais"] --> entrada{"Entrada no terminal<br/>Matrícula planeada?"}
    entrada -->|Sim| cais["Embarque/Desembarque no cais<br/>Pode continuar noutro serviço"]
    entrada -->|Não| escolha["Escolha do serviço<br/>Ou não planeado"]
    escolha --> cais
    cais --> saida["Saída<br/>Tarifa e registo"]
  end
  plano --> operacao
```

### Workflow dos pedidos

Os utilizadores dos operadores fazem o pedido e o Admin responde. Só a nova circulação se pede em **Pedidos**; os
outros tipos partem do detalhe da circulação. Nada muda no planeamento até o pedido ser aceite.

```mermaid
flowchart TD
  tipo{"Operador<br/>Tipo de pedido?"}
  tipo --> nova["Nova circulação<br/>Horas, origem/destino e dias"]
  tipo --> horario["Novo horário<br/>Horas e dias em que se aplica"]
  tipo --> diasPedidos["Alteração de dias<br/>Dias a marcar e a retirar"]
  tipo --> alteracao["Alteração<br/>Período e novas horas"]
  tipo --> remocao["Remoção<br/>Data a partir da qual termina"]
  nova --> pendente["Pedido pendente"]
  horario --> pendente
  diasPedidos --> pendente
  alteracao --> pendente
  remocao --> pendente
  pendente --> analise["Admin analisa<br/>Verifica o encaixe, exceto na remoção"]
  analise --> decisao{"Decisão do Admin"}
  decisao -->|Rejeitar| rejeitado["Rejeitado<br/>Com resposta ao operador"]
  decisao -->|Aceitar sem aplicar| mao["Aceite<br/>Admin altera a circulação à mão"]
  decisao -->|Aceitar e aplicar| aplicar{"Aceite<br/>Aplicação automática"}
  aplicar -->|Nova circulação| criada["Circulação criada<br/>Com os dias pedidos"]
  aplicar -->|Alteração de dias| calendario["Dias marcados e retirados<br/>Declaração sem alteração"]
  aplicar -->|Novo horário| horarioCriado["Horário criado<br/>Com os dias pedidos"]
  aplicar -->|Alteração| horas["Horas mudadas no período"]
  aplicar -->|Remoção| dias["Dias retirados a partir da data"]
  horarioCriado --> versao["Nova versão da declaração<br/>Se existir"]
  horas --> versao
  dias --> versao
  criada --> declaracao["Nova declaração<br/>Versão 00"]
```

## Perfis e segmentação por operador

- **Admin**: vê e edita tudo (operadores, paragens, circulações, feeds GTFS, registos e utilizadores).
- **Utilizador**: está associado a um **operador** (obrigatório, definido pelo Admin em **Utilizadores**) e só vê a
  informação desse operador: circulações (e calendário, percurso, horas no TIC), paragens usadas nessas circulações e
  feeds GTFS do operador. Não vê os menus Operadores e Registos e não edita: tudo o que quer mudar
  no planeamento é submetido por **pedido** (nova circulação, novo horário, alteração de dias, alteração de horas ou remoção).
  O Admin aceita, com aplicação automática ou sem ela, ou rejeita (ver **Workflow dos pedidos**).

Os filtros globais estão no `ApplicationDbContext`; o operador do utilizador vai numa claim da sessão
(`AppClaimsPrincipalFactory`). Mudar o operador ou o perfil de um utilizador termina as sessões abertas dele.
O `SaveChanges` continua a impedir alterar registos de outro login a quem não é Admin. Não há registo público.

### Verificação em dois passos (MFA por email)

Opcional e desligada por omissão (`Mfa:Ativo` = `false`). Ligada, aplica-se a **todos** os utilizadores: depois da palavra-passe é
pedido um código de 6 algarismos enviado para o email do login, válido durante pelo menos 5 minutos. Só se envia um código por minuto,
e os códigos errados contam para o bloqueio da conta (5 tentativas, 15 minutos). Não precisa de migração e não afeta a API dos operadores.

Antes de ligar, confirme que o envio de email funciona (secção `Email`, a mesma dos alertas) e que o email de cada utilizador,
sobretudo o dos Admin, existe e recebe correio: os `@apptic.local` de teste não recebem. Com `Mfa:Ativo` e sem `Email:Servidor` e
`Email:Remetente` a aplicação não arranca.

Para ligar em produção, no PowerShell do servidor como administrador (as variáveis `Email__*` só se ainda não existirem;
se o servidor SMTP não pedir autenticação, omitir `Email__Utilizador` e `Email__Password`):

```powershell
$valores = [ordered]@{
  'Email__Servidor' = '<servidor SMTP>'; 'Email__Remetente' = '<remetente>'
  'Email__Utilizador' = '<utilizador>'; 'Email__Password' = '<palavra-passe>'
  'Mfa__Ativo' = 'true'
}
foreach ($v in $valores.GetEnumerator()) {
  & "$env:windir\system32\inetsrv\appcmd.exe" set config -section:system.applicationHost/applicationPools "/+[name='AppTIC'].environmentVariables.[name='$($v.Key)',value='$($v.Value)']" /commit:apphost
}
& "$env:windir\system32\inetsrv\appcmd.exe" recycle apppool AppTIC
```

Configurar o `Email` liga também o envio dos alertas aos Admin. Para desligar o MFA (por exemplo, se o servidor de email falhar e
ninguém conseguir entrar), retirar a variável e reciclar:

```powershell
& "$env:windir\system32\inetsrv\appcmd.exe" set config -section:system.applicationHost/applicationPools "/-[name='AppTIC'].environmentVariables.[name='Mfa__Ativo']" /commit:apphost
& "$env:windir\system32\inetsrv\appcmd.exe" recycle apppool AppTIC
```

## Arrancar em desenvolvimento

```bash
docker compose up -d                       # PostgreSQL 18 em localhost:5432 (postgres/postgres)
cd src/AppTIC.Web
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Username=postgres;Password=postgres;Database=tic_plan"   # uma vez
dotnet run                                 # aplica as migrações e cria o Admin
```

Logins de teste (criados no arranque em Development, definidos em `Seed` no `appsettings.Development.json`):

| Login | Palavra-passe | Perfil |
|---|---|---|
| `admin@apptic.local` | `Admin12345` | Admin (vê todos os dados) |
| `rne@apptic.local` | `Rne12345` | Utilizador – Rede Nacional de Expressos |
| `flixbus@apptic.local` | `Flixbus123` | Utilizador – FlixBus |

Só são criados se ainda não existirem. Para produção, defina apenas `Seed:AdminEmail`/`Seed:AdminPassword` e crie os restantes utilizadores em **Utilizadores**.

Configuração (`appsettings.json` ou variáveis de ambiente, ex. `ConnectionStrings__DefaultConnection`):

- `ConnectionStrings:DefaultConnection` – ligação PostgreSQL. Tem a palavra-passe, por isso não fica no repositório: em desenvolvimento usa user-secrets (ver acima), no servidor a variável de ambiente `ConnectionStrings__DefaultConnection` (ver instalação no IIS). Sem ela a aplicação não arranca
- `Seed:AdminEmail`, `Seed:AdminPassword` – primeiro Admin (só é criado se não existir)
- `Syncfusion:LicenseKey` – chave de licença Syncfusion (sem ela aparece o aviso de versão de avaliação); não fica no repositório: em desenvolvimento usa user-secrets (`dotnet user-secrets set "Syncfusion:LicenseKey" "<chave>" -p src/AppTIC.Web`), no servidor a variável de ambiente `Syncfusion__LicenseKey` (ver instalação no IIS); `Syncfusion:Version` deve coincidir com o pacote NuGet
- `Transito:ApiKey` – chave da TomTom Traffic API para o trânsito no mapa do Tempo real (sem ela o trânsito fica desligado); não fica no repositório: em desenvolvimento usa user-secrets (`dotnet user-secrets set "Transito:ApiKey" "<chave>" -p src/AppTIC.Web`), no servidor a variável de ambiente `Transito__ApiKey` (como as outras chaves, na instalação no IIS)
- `Mfa:Ativo` – pede no login um código enviado por email (false por omissão, ver [Verificação em dois passos](#verificação-em-dois-passos-mfa-por-email))
- `Gtfs:StoragePath` – pasta dos .zip (por omissão `App_Data/gtfs`, um subdiretório por login); `Gtfs:MaxUploadBytes`
- `Database:MigrateOnStartup` – aplica migrações no arranque (true por omissão)

Script SQL completo da base de dados: [`database/apptic_schema.sql`](database/apptic_schema.sql) (ver [`database/README.md`](database/README.md)).

Migrações: `dotnet tool restore && dotnet ef migrations add <Nome> -p src/AppTIC.Web -o Data/Migrations`.

## Instalação no IIS (servidor 10.0.30.97)

A aplicação corre no IIS com o ASP.NET Core Module (in-process). A base de dados é a `tic_plan` do PostgreSQL/PostGIS
no mesmo servidor (ligação na variável de ambiente `ConnectionStrings__DefaultConnection` do application pool, passo 8); as migrações aplicam-se no arranque.

**Uma vez, no servidor**

1. Instalar o **ASP.NET Core 10 Hosting Bundle** (inclui o runtime e o módulo do IIS) e reiniciar o IIS (`iisreset`).
2. Criar as pastas `C:\AppTIC\site` (aplicação), `C:\AppTIC\dados\gtfs` (feeds GTFS) e `C:\AppTIC\dados\keys`
   (chaves das sessões). Os caminhos estão em `appsettings.Production.json`.
3. No Gestor do IIS, criar o application pool **AppTIC** com *.NET CLR version* = **No Managed Code**.
4. Criar o site **ticplanner.mobtporto.pt** com caminho físico `C:\AppTIC\site`, o pool AppTIC e os bindings
   `https` · porta 443 · nome de anfitrião `ticplanner.mobtporto.pt` · *Require Server Name Indication* ·
   certificado de `ticplanner.mobtporto.pt` (ou `*.mobtporto.pt`), e `http` · porta 80 · `ticplanner.mobtporto.pt`
   (a aplicação redireciona para https e envia HSTS). Endereço em produção: `https://ticplanner.mobtporto.pt/`.
   O registo DNS `ticplanner.mobtporto.pt` aponta para `10.0.30.97`. Também funciona como aplicação dentro de um site
   existente (p.ex. `/TICPlanner` no Default Web Site): os links e redirecionamentos usam sempre a raiz da aplicação
   (`~/`, `Url.Action`), nunca `/`. Se o log indicar *"Failed to determine the https port for redirect"*, acrescentar
   `ASPNETCORE_HTTPS_PORT=443` às variáveis de ambiente do `web.config`.
5. Dar permissão de **Modificar** em `C:\AppTIC\dados` à conta `IIS AppPool\AppTIC`:
   `icacls C:\AppTIC\dados /grant "IIS AppPool\AppTIC:(OI)(CI)M"`
6. Abrir as portas 443 e 80 na firewall do Windows, se for acedida a partir de outras máquinas.
7. Para criar o primeiro administrador numa base vazia, definir `Seed:AdminEmail` e `Seed:AdminPassword`
   (p.ex. como variáveis de ambiente `Seed__AdminEmail`/`Seed__AdminPassword` no `web.config` publicado) e retirá-los depois.
8. Definir a ligação à base de dados e a chave de licença Syncfusion no application pool (não no `web.config`, que é substituído em cada versão),
   no PowerShell como administrador, e reciclar o pool:

   ```powershell
   & "$env:windir\system32\inetsrv\appcmd.exe" set config -section:system.applicationHost/applicationPools "/+[name='AppTIC'].environmentVariables.[name='ConnectionStrings__DefaultConnection',value='Host=localhost;Port=5432;Username=<utilizador>;Password=<palavra-passe>;Database=tic_plan']" /commit:apphost
   & "$env:windir\system32\inetsrv\appcmd.exe" set config -section:system.applicationHost/applicationPools "/+[name='AppTIC'].environmentVariables.[name='Syncfusion__LicenseKey',value='<chave>']" /commit:apphost
   & "$env:windir\system32\inetsrv\appcmd.exe" recycle apppool AppTIC
   ```

**Em cada versão**

```bash
dotnet publish src/AppTIC.Web -p:PublishProfile=IIS
```

Copiar o conteúdo de `src/AppTIC.Web/bin/Release/net10.0/publish-iis/` para `C:\AppTIC\site`. Antes de copiar, parar o
site ou pôr na pasta um `app_offline.htm` (o IIS liberta os ficheiros e mostra essa página); retirá-lo no fim.

O `web.config` define `ASPNETCORE_ENVIRONMENT=Production` e aumenta o limite de upload do IIS (30 MB por omissão) para os
200 MB de `Gtfs:MaxUploadBytes`. Para ver erros de arranque, pôr `stdoutLogEnabled="true"` no `web.config` do servidor
(cria `C:\AppTIC\site\logs`). Os browsers precisam de acesso à internet para o Syncfusion e o OpenLayers (CDN).

## Feeds GTFS

Carregar um .zip guarda o ficheiro, calcula o SHA-256 (avisa se for duplicado) e valida: ficheiros obrigatórios
(agency, stops, routes, trips, stop_times, calendar e/ou calendar_dates), cabeçalhos, contagens e datas/versão do
`feed_info.txt`. Antes de ser guardado passa por uma verificação de segurança (`GtfsZipSeguranca`), que recusa o zip inteiro se tiver
algo que não seja `.txt` ou `locations.geojson`, texto que não seja UTF-8 ou com conteúdo binário (ex. uma `.dll` com o nome trocado),
cabeçalhos sem as colunas do GTFS, ficheiros obrigatórios em falta, palavra-passe, ligações simbólicas, caminhos com `..`, dados escondidos
ou tamanhos anormais (`Gtfs:MaxDescomprimidoBytes`, 2 GB por omissão). A recusa fica nos Registos. "Revalidar" faz a mesma verificação aos
feeds já guardados, e os GTFS descarregados da STCP e da Metro também passam por ela. Cada passo (carregamento, validação, descarga, eliminação) fica no registo do feed e no registo do login.

Cada feed é associado a um **operador**. Depois da validação é gerado um **GTFS filtrado TIC**, com a mesma lógica do
GTFS_Agg: viagens com pelo menos um `stop_time` numa paragem do TIC → os seus `stop_times`, `trips`, `routes`, `stops`
(e estações-mãe), `calendar`/`calendar_dates`, `shapes`, `frequencies` e `transfers` referenciados. As paragens do TIC são
os `stop_id` definidos na ficha do operador (campo "Paragens do TIC no GTFS"); se estiver vazio, usa
`Gtfs:ParagensTicPorOmissao` do `appsettings.json` (RNE `100`, FlixBus `cd022a5c-…`, CP `94_2006`, STCP `TIC1-3`/`CMP1,2,5,6`,
Metro `5703`). Os `stop_id` são os originais de cada feed, sem o sufixo de origem (`_S2JE`, `_5G5E`, …) que o GTFS_Agg acrescenta.

**Cruzamento** (página do feed › Cruzar com circulações, por plano de operação, e coluna "Circulação" no Tempo real): para já o GTFS não cria circulações,
só serve para as cruzar, sempre com o GTFS filtrado TIC (`Gtfs:ImportarCirculacoes: true` volta a ativar a importação). O código da
circulação sai do `trip_id`: FlixBus `1000-10-0900032027-PGA#LBO-00` → `1000TN10`; Rede Expressos (RNE e operadores do grupo)
`101750:00801:63:0` → `008-01`; a linha vem do `bus_number` do `trips.txt` (coluna deles, fora do modelo GTFS). Depois compara-se o
`departure_time` no TIC com a partida ou a chegada do horário, nos dias do ano do plano em que ambos se realizam. As horas passam do `agency_timezone` (a FlixBus publica em UTC) para a hora de Lisboa.

**Aplicar** grava o `trip_id` nos horários do plano (`horarios.trip_id`): os de hora igual todos de uma vez; os de hora diferente ou sem
dias em comum, só os que o Admin assinalar. As horas não mudam. Um horário guarda um só `trip_id`: quando o GTFS tem vários com o mesmo
código (a FlixBus publica um por mês), fica o que se realiza à mesma hora em mais dias, e a página mostra quantos ficam de fora.

## Planos de operação (Dados › Planos de operação, só Admin)

Um plano por operador (ou grupo) e ano civil, com o código `TIC-Ano-Operador-Número`. **Gerar plano** cria os planos de um
ano a partir das circulações já registadas: mostra, por operador, as que têm dias nesse ano e associa-as ao plano em vigor
(criado se não existir). Uma circulação com dias também noutros anos é separada: os dias do ano passam para uma cópia no
plano (com os horários, viaturas planeadas e serviços desses dias) e os restantes ficam na original. Se o ID de
viagem já existir no plano, a circulação fica como está. 
O ano nunca se escolhe à mão: vem dos dias. Ao marcar dias no calendário de uma circulação, ela fica no plano do ano desses
dias (uma circulação por ano, com o mesmo ID de viagem; o calendário mostra todos os anos). Nas importações do GTFS e do Excel,
cada ano com dias vai para o plano desse ano (no GTFS, um lote por ano). Em todos os casos o plano é criado se não existir.

**Apagar** permite escolher: o plano completo ou só os horários, percursos e/ou calendários. Vai tudo para o caixote de lixo e
pode ser restaurado (as partes ficam numa cópia em `plano_partes_lixo`; ao restaurá-las, as que o plano tiver vão para o lixo). No segundo caso o plano e as circulações mantêm-se, para importar de novo só essas partes de um Excel
corrigido. O percurso pertence ao horário e cada dia indica o seu horário: apagar os horários apaga também os outros dois.

## Horários

Uma circulação tem um ou mais **horários** (`Horario`: H1, H2, …), cada um com chegada e partida no TIC, percurso e `trip_id`
opcional. Cada dia (`circulacao_dias.horario_id`) usa um só horário: é daí que o resto da aplicação lê as horas.

- **Editar um horário** corrige todos os dias que o usam, incluindo os passados. **Mudar horas num período** passa só esses dias
  para outro horário, com o mesmo percurso, e divide a ligação aos calendários (`calendario_horarios.de/ate`).
- `circulacoes.chegada`, `partida` e `trip_ids` são cópias, atualizadas pela aplicação: horas do horário em vigor (o do próximo
  dia, ou o do último) e `trip_id` de todos os horários.
- As importações criam um horário por circulação. Os dias com horas mudadas à mão mantêm-nas ao voltar a importar.
- No Excel, sem partida a linha **termina** no TIC e sem chegada **inicia**. A importação preenche a hora em falta com o tempo de
  embarque/desembarque definido em Cais do terminal (`configuracoes_terminal.tempo_embarque_minutos`, 14 min por omissão) e guarda em
  `horarios.calculada` qual das horas não é real: a simulação, os painéis e o interlining continuam a tratá-la como início ou fim de linha.
- O `trip_id` (para cruzar com o tempo real) vem do GTFS; nas circulações do Excel ou manuais indica-se no horário.

A migração `HorariosDaCirculacao` converte os períodos de horas em horários e confirma, dia a dia, que nenhuma hora muda; se
mudasse, anulava-se. Faça uma cópia da base antes de a aplicar.

## Tempo real

O Admin vê todos os operadores. Os utilizadores dos operadores só recebem os dados do seu operador (ou dos do seu grupo), na
página e na API (`TempoRealAcesso`). FlixBus, STCP, CP e Metro do Porto são reconhecidos pelo nome do operador; os restantes, sem
tempo real, aparecem pelo horário registado.

**Trânsito**: o mapa mostra acidentes, congestionamentos, obras e cortes da TomTom (`TransitoPorto`), só no retângulo da zona do
Porto (`Transito:LongitudeMin`, `LatitudeMin`, `LongitudeMax`, `LatitudeMax`), igual para todos os utilizadores. O plano gratuito dá
2500 pedidos por mês; um job Quartz (`TransitoJob`) faz no máximo 2475 (`MaxPedidosMes`, 1% abaixo), espalhados pelo mês: cerca de
um a cada 18 minutos, haja ou não alguém na página. A contagem fica em `Transito:StoragePath` e sobrevive a reinícios, mas é de cada
instalação: com a mesma chave em desenvolvimento e no servidor, divida o limite pelos dois ou use `Transito:Ativo = false` num deles.
No IIS o application pool tem de ficar sempre ligado (senão o job para ao fim de 20 minutos sem visitas):
`appcmd set apppool AppTIC /startMode:AlwaysRunning /processModel.idleTimeout:00:00:00` e, para arrancar sem visitas,
`appcmd set app "ticplanner.mobtporto.pt/" /preloadEnabled:true`. O NAP Portugal (DATEX II) não é usado: em 02/01/2027 só publicava uma obra em todo o país, fora do Porto.

## API dos operadores (`/api/v1`)

A documentação dos métodos, com exemplos, está na página **API** do Admin e, para os
operadores, em **Dados › Documentação da API** (`Views/Shared/_ApiDocumentacao.cshtml`).

OAuth 2, *client credentials*. O Admin cria os clientes em **API**: cada um age em nome de um utilizador do operador, com os
mesmos filtros das páginas. O segredo só se mostra ao criar ou renovar. Desativar o cliente ou o utilizador corta o acesso de
imediato, mesmo com tokens ainda válidos (duram 1 hora).

```bash
curl -d grant_type=client_credentials -d client_id=<id> --data-urlencode client_secret=<segredo> https://ticplanner.mobtporto.pt/api/oauth/token
curl -H "Authorization: Bearer <token>" -H "Content-Type: application/json" -d '<corpo>' https://ticplanner.mobtporto.pt/api/v1/matriculas
```

| Endpoint | Corpo | Efeito |
|---|---|---|
| `POST /circulacoes/dias/adicionar` | `{"Viagem":"V1","Datas":["2027-03-20"],"Horario":"H1","Motivo":"Reforço"}` | Cria um **pedido** de alteração de dias (202) e um alerta para o Admin |
| `POST /circulacoes/dias/retirar` | igual | Igual, para os dias deixarem de se realizar |
| `GET /pedidos/{id}` | | Estado do pedido e resposta |
| `GET /matriculas?data=2027-03-11` | | Serviços do dia (por omissão amanhã), matrículas e até quando se alteram |
| `POST /matriculas` | `{"Data":"2027-03-11","Servicos":[{"Viagem":"V1","Matricula":"AA00BB","Desdobramentos":["CC11DD"]}]}` | Substitui as matrículas de cada serviço |

- A circulação indica-se por `Viagem` (ID de viagem) ou `IdTic`. `Horario` só é preciso se houver vários horários. `Motivo` é opcional.
- **Dias**: de amanhã ao fim do ano seguinte, um ano por pedido. O plano só muda quando o Admin aceita, como nos outros pedidos.
  Se alguma data for inválida nada é gravado (422, com os motivos).
- **Matrículas**: cada dia abre na véspera e cada serviço altera-se até 30 minutos antes da entrada planeada no terminal
  (`Operacao:AntecedenciaMatriculasMinutos`), o mesmo prazo da página Matrículas do dia seguinte. Cada serviço é aceite ou rejeitado por si; 422 só se todos forem rejeitados.
- **Desdobramentos**: na Exportação, o serviço sai uma vez por viatura, a principal primeiro. As matrículas geradas ou
  acrescentadas na simulação de operação não saem na exportação.

**Plano MatriculasD1** (`matriculas_d1`): um job Quartz (`Operacao:CronMatriculasD1`, 00:05, e no arranque) abre o dia seguinte,
fecha o anterior e apaga o que tem mais de 5 anos (`Operacao:RetencaoMatriculasAnos`) desta tabela, de `matricula_registos` e de
`plano_viaturas`. `matricula_registos` guarda cada alteração (quem, quando, por onde). Nenhuma das duas primeiras depende das
circulações, para o histórico se manter quando um plano é substituído. Vê-se em Matrículas do dia seguinte › Histórico. Como o
trânsito, precisa do application pool sempre ligado; se esteve parado, o job recupera os dias em falta no arranque.

**TimescaleDB** (opcional): as chaves já incluem a data. Com a extensão instalada, [`database/timescale_matriculas.sql`](database/timescale_matriculas.sql)
converte as duas tabelas em hypertables.

**Alertas**: aparecem no sino do menu dos Admin e seguem por email, com novas tentativas se o servidor falhar. Configuração em
`Email` (`Servidor`, `Porta`, `Seguranca`, `Utilizador`, `Remetente`, `Destinatarios`, `UrlBase`); sem `Servidor` e `Remetente` não se envia
nada, e sem `Destinatarios` vai para todos os Admin ativos. A palavra-passe (`Email:Password`) não fica no repositório: user-secrets em
desenvolvimento, variável de ambiente `Email__Password` no application pool.

## Calendários e feriados

Os calendários gerem-se no detalhe da circulação, no cartão **Calendário anual** (Períodos e frequências). Um **calendário** define em que dias se realizam os seus horários: período, dias da semana → feriados (cada um "dia normal",
"não circula" ou "circula"; se dois calharem no mesmo dia, "não circula" prevalece) → recorrência (todas as semanas, a cada N
semanas, ocorrências no mês) → exceções. Ao guardar, os dias calculados substituem os das circulações desses horários nesse
período. Uma circulação pode ter vários calendários no mesmo período (ex.: dias úteis com um horário e sábados com outro), desde
que não calhem no mesmo dia. Um calendário também pode aplicar-se a outras circulações. Retirar o horário ou eliminar o calendário não apaga dias.

Cada horário pode ter uma **vigência** (`horarios.vigencia_inicio/vigencia_fim`; vazio = sem limite): só contam os dias do calendário,
marcados à mão ou importados que estejam dentro dela. Encurtá-la retira os dias que ficam fora; alargá-la volta a marcar os do
calendário, e é recusada se nesses dias já houver outro horário. Vale também para o mesmo horário nos planos dos outros anos.

**Feriados**: nacionais e dos 17 municípios da Área Metropolitana do Porto, importados por ano (calculados por
`FeriadosRegras`, ou municipais do OpenHolidays/SAPO). Importar um feriado já gravado noutra data desse ano substitui a data. Depois de alterar feriados, a página propõe recalcular os calendários
abrangidos; isso repõe os dias da regra e perde alterações feitas à mão na circulação.

**Quem altera**: só o Admin grava horários, calendários e dias; os operadores submetem pedidos (`PedidoDiasService` aplica os de novo
horário e de alteração de dias). A antiga opção "carga manual" do operador já não existe no ecrã e a coluna `operadores.carga_manual`
ficou sem efeito. Os feriados são geridos só pelo Admin (importação e edição) e consultados por todos os utilizadores; em cada
calendário escolhe-se se a circulação se realiza ou não nesses dias. Um calendário é visível para o operador das suas circulações
(`Calendario.OperadorId`, calculado ao guardar) ou para o grupo, se forem de vários operadores do grupo.

## Importações (lotes) e folha Excel de planeamento

Cada importação em bloco fica registada na tabela `importacoes` com um **nº de importação**; as circulações criadas ou
atualizadas guardam esse nº (`circulacoes.importacao_id`). No menu **Importações** (Admin) pode, por lote: ver as
circulações, **voltar a importar**, **atualizar** (Excel: carregar um ficheiro novo no mesmo nº) e **eliminar** (apaga as
circulações do lote com calendário, percurso e pedidos; paragens e operadores mantêm-se).

- **GTFS**: a importação na página do feed cria um lote novo; "Voltar a importar" repete-a no mesmo lote (mesmo intervalo
  e rotas por omissão).
- **Excel** (`Importações → Importar do Excel`): folha de planeamento com as folhas `info_operador`, `paragens`,
  `circulações`, `calendário` e `percursos` (vários operadores no mesmo ficheiro; colunas encontradas pelo nome do
  cabeçalho). O carregamento não altera nada: mostra o que vai ser criado/atualizado e só depois se aplica. Operador ↔ NIF
  (os existentes não são alterados), paragem ↔ `paragem_id`, circulação ↔ `viagem_id` (se o `viagem_id` se repetir na folha,
  fica `viagem_id/ID_TIC`). O ficheiro fica guardado em `Gtfs:StoragePath/excel`.
  Antes disso é recusado (`XlsxSeguranca`) se tiver macros (mesmo um `.xlsm` com o nome trocado), controlos ActiveX, objetos embutidos,
  ligações DDE/OLE ou conteúdo que não seja XML, imagens ou definições de impressora.
- **Importar só algumas partes** (Excel): no detalhe do lote escolhe-se entre operadores e circulações, paragens, horários,
  percursos e calendários. Sem "Operadores e circulações" não se cria nada: corrigem-se só as circulações que já estão nos
  planos em vigor (as outras da folha são contadas num aviso) e elas continuam a pertencer à importação que as criou. As
  alterações aplicam-se ao período do calendário da folha e não mexem nos horários editados à mão. Não é preciso apagar antes.
- **Comparação com o GTFS**: no detalhe de um lote Excel escolhe-se um feed (GTFS filtrado TIC) e comparam-se horas de
  chegada/partida no TIC, dias (no período comum aos dois calendários) e sequência de paragens. A correspondência é pelo
  ID de viagem: igual ao `trip_id` ou a uma das suas partes sem pontuação (`008-01` ↔ `101750:00801:63:0`).
  A importação do GTFS usa o `trip_id` como ID de viagem e a do Excel o `viagem_id`: importar os dois para o mesmo
  operador cria circulações em duplicado (a página avisa e indica o lote GTFS a eliminar).

## Simulação de operação (Simulação › Simulação de operação, só Admin)

Simula a operação real de um dia com matrículas, como o STCP_ANALYZER faz em pós-processamento com os dados reais.

- **Frota** (`viaturas`): matrícula, operador (nome da lista do TIC) e se está autorizada. No primeiro arranque carrega a
  lista de referência `Data/Seed/frota-tic.tsv`; na página pode colar-se outra lista (Operador ⇥ Matrícula ⇥ SIM/NÃO).
  O nome liga-se aos operadores da aplicação pela designação/abreviatura (`REDE EXPRESSOS` ↔ RNE e o grupo REDE EXPRESSOS).
- **Plano de viaturas do dia** (`plano_viaturas`): matrícula(s) que o operador diz que vai usar em cada serviço
  (circulação nesse dia). Uma viatura pode fazer vários serviços e um serviço pode ter várias viaturas. "Gerar plano"
  atribui viaturas da frota autorizada por ordem cronológica, encadeando quem termina no TIC com o serviço seguinte do
  mesmo operador; sem frota usa matrículas fictícias (`ROD08001`).
- **Entrada no terminal**: lê a matrícula à hora simulada. Planeada para um serviço por realizar (até 4 h de atraso,
  1,5 h de avanço) → entra automaticamente; o cais do plano do dia (Algoritmo de Otimização, por região) mantém-se se
  estiver livre, senão é reatribuído. Matrícula errada ou desconhecida → lista dos serviços possíveis (os do operador da
  frota primeiro) ou "não planeado". Se o serviço termina no TIC e o mesmo operador tem partidas nos 20 min seguintes,
  pergunta "Vai iniciar outro serviço sem sair do terminal?" e mostra-as.
- **Registo** (`estadias_terminal`, `estadia_servicos`): por passagem, matrícula real; por serviço, matrícula planeada,
  modo de identificação, atrasos à entrada e à partida; cais planeado/atribuído e tarifa à saída (tarifário do TIC com
  IVA: planeado 4,92 € por 15 min; não planeado 55 € + 4,92 € por 15 min adicionais). Exportável em CSV.
