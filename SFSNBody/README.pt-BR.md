# SFS N-Body 0.8.10

<img src="art/N-Body-Eclipse-512.png" alt="Uma trajetória violeta contorna o crescente prateado de um planeta" width="180">

Por **Tropsz**. Para Spaceflight Simulator 1.6.00.24 da Steam, build 27471405. Baixe o [ZIP de teste da 0.8.10](https://github.com/Tropsz/SFS-NBody/releases/download/v0.8.10/SFSNBody-0.8.10.zip) e extraia a pasta `SFSNBody` dentro de `Mods`. Mantenha `NBodyIcon.png` junto de `SFSNBody.dll` para a logo aparecer na lista de mods. O jogo lê a imagem localmente, sem precisar de internet.

## Orbit Maneuver

Abra **F8 → Orbit Maneuver**. O cálculo roda em segundo plano. Escolha entre queima manual e impulso instantâneo programado por etapa. A aba **Rota** tem controles separados para avançar o relógio e posicionar os planetas.

1. Escolha o planeta de **Partida** e ajuste a altitude da **Órbita circular** de espera em passos de 1 km com − e +. O mínimo fica 1 km acima do maior valor entre o topo da atmosfera física e a elevação máxima do terreno, com arredondamento para cima. Uma atmosfera de 30 km dá 31 km na Terra de exemplo. Com 40 km de atmosfera, o mínimo passa a 41 km se o relevo ficar abaixo desse topo. A saída supõe uma órbita no mesmo sentido em que o planeta gira ao redor da estrela. Perto de uma lua, o planejador sugere o planeta dela.
2. Em **Após a partida → Personalizado**, digite o teto de Δv em m/s e confirme com **OK**. O teclado aceita ponto ou vírgula e até três casas decimais. **Auto** remove o teto personalizado. Use **0** para procurar só sobrevoos sem propulsão após a primeira queima. O planejador começa com as datas próximas e amplia o intervalo da primeira rodada até 1.000 anos. Se a busca não encontrar uma opção compatível, o programa continua tentando em segundo plano com outras datas e tempos de voo. Não há prazo para terminar. Quando a precisão numérica limita datas ainda mais distantes, o programa continua a explorar novas combinações no intervalo disponível. Use **Cancelar** para parar. Uma busca sem solução pode durar indefinidamente. Pedidos inválidos e limites abaixo do custo mínimo físico de uma captura ou pouso são recusados de imediato. A duração da curva roxa continua independente, com máximo de 10 anos.
3. Use **Adicionar planeta** para montar até 12 visitas a planetas que orbitam diretamente a estrela. Clique no nome para substituir um destino. Clique no botão à direita do nome para alternar **Sobrevoo**, **Órbita** e **Pouso**. O pouso só aparece em astros com terreno no SFS. Ao substituir um destino de pouso por um astro sem terreno, a opção muda para órbita.
4. Use as setas para reordenar as paradas, o botão de apagar para remover uma visita e a roda do mouse para percorrer a lista. Cada parada mantém sua opção ao mudar de lugar. É possível visitar o mesmo planeta duas vezes seguidas. Em Terra → Vênus → Vênus, o segundo encontro ocorre depois de uma ou mais voltas completas em torno da estrela. A rota precisa respeitar o limite de Δv e a geometria dos dois sobrevoos.
5. **Ajustes de curso** começa ligado. Deixe a opção ativa para procurar datas que exigem uma correção no caminho. Desligue para pesquisar apenas as partidas com os tempos originais dos trechos.
6. Com um único destino em **Sobrevoo**, **Sobrevoo extra** começa ligado. O mod compara o trajeto direto com uma passagem pelo planeta intermediário de maior potencial gravitacional na altitude mínima, entre as duas órbitas e no mesmo sentido. A escala só entra se diminuir o Δv total e melhorar a avaliação de tempo e custo. Desligue a opção para voar direto. Rotas com várias visitas mantêm a ordem exata da lista.
7. Clique em **Calcular**. A contagem aproximada indica quantas trajetórias foram avaliadas. Você pode cancelar a busca. O resultado abre em **Manobra** na primeira queima. **Rota** compara custo, duração e janela. **Detalhes** mostra os dados da etapa e o total estimado.

### Como ler o Δv

A coluna **Δv total** inclui a primeira queima para sair da órbita de espera. **Após a partida** soma os impulsos seguintes, inclusive assistências com motor, ajustes, capturas, pousos e novas partidas. O valor de cada opção é o teto desse segundo gasto. Um sobrevoo pode consumir zero após a partida e ainda precisar de uma queima inicial considerável.

| Após a partida | Como a busca escolhe a rota |
| --- | --- |
| **≤ 100 m/s** | Dá mais peso ao combustível e evita longas esperas por economias pequenas. |
| **≤ 500 m/s** | Dá mais peso ao tempo de voo e à espera quando existe uma opção mais econômica. |
| **Sem limite** | Permite todas as queimas. Favorece voos rápidos e ainda considera combustível e espera. Quando as opções anteriores são inviáveis, prioriza reduzir o consumo. |
| **Personalizado** | Procura uma solução dentro do seu teto. Por exemplo, 5 m/s para a missão inteira após a saída. Se usar 3 m/s em uma assistência, sobram 2 m/s para as demais manobras. |

Um traço na tabela indica que a busca não encontrou uma solução dentro do limite. Clique na quarta linha em **Rota** para escolher o resultado personalizado. Clique de novo para editar o teto e recalcular. O contador de tentativas mostra o número da rodada a partir da segunda. Uma solução para outro limite não encerra uma busca personalizada. Em sequências de sobrevoos com teto de até 100 m/s, a busca também ajusta os tempos de voo em conjunto para aproximar as velocidades de entrada e saída em cada periastro. O total em **Após a partida** inclui o que já foi gasto e a reserva para as etapas restantes. O mod usa o maior valor entre o impulso planejado e o registrado em cada etapa, soma as queimas avulsas e bloqueia ajustes e impulsos programados acima do limite. O controle manual dos motores e do RCS continua com você. Queimas manuais podem ultrapassar o teto. O tempo em **Voo** começa na primeira queima e inclui as paradas. O horário de partida indica a espera. Em **Rota**, + indica tempo futuro e − indica tempo passado. Em **Manobra**, T− é o tempo que falta e T+ é o tempo decorrido desde a manobra.

### Retomar missão

**Voltar** leva ao editor e oculta a marca da manobra. **Retomar missão** no alto do editor reabre o último plano calculado com sucesso nesse mundo. Dá para recuperar o plano mesmo depois de mudar a lista, cancelar uma nova busca ou reiniciar o jogo. Uma nova busca bem-sucedida substitui a anterior. A versão 0.8.10 lê as missões de 0.8.3 a 0.8.9. Para ajustar um voo antigo, confira o teto salvo e use **Corrigir curso** antes do próximo encontro.

A pasta `SFSNBody/Missions` dentro de `Application.persistentDataPath` guarda um arquivo do mod por combinação de nome do mundo, sistema e dificuldade. Ele contém os destinos, o tipo de chegada, as soluções, o limite de Δv, a data selecionada, as correções e a etapa. A partir da versão 0.8.6 o mod também grava o Δv usado após a partida enquanto acompanha a missão. A medição detalhada de cada motor fica na memória da nave. Arquivos antigos só têm os custos planejados. Ao retomar uma missão logo após a partida, o mod pode reconhecer que a nave já acelerou e calcular a diferença de velocidade a partir da posição atual. Não restaura um impulso armado. Se os corpos ou seus parâmetros principais mudarem, recalcule a rota.

### Posicionar os planetas

Em **Rota**, cada linha oferece **−5 min** e **−1 min** enquanto o horário de destino ainda estiver no futuro. O alvo é a abertura da janela. A melhor saída pode ocorrer mais tarde.

- **Avanço orbital** usa o timewarp do SFS. O jogo precisa permitir o avanço e pode interrompê-lo por proximidade do terreno, troca de nave ou cancelamento.
- **Mover planetas** reposiciona instantaneamente os planetas nas fases previstas para cinco minutos ou um minuto antes da janela. A hora do mundo, a posição e velocidade da nave em relação ao astro local e as órbitas locais das luas ficam preservadas. Os horários do plano mudam junto com os planetas. **Restaurar planetas** remove o deslocamento. A mudança afeta os encontros de todas as naves, especialmente em órbita da estrela.
- Com **Astros dinâmicos**, o comando reinicializa a simulação nas órbitas aproximadas do plano. Ele não integra todos os anos pulados. Restaurar reinicia a partir das órbitas originais do jogo. A evolução dinâmica anterior ao salto pode diferir.
- O deslocamento fica fora dos arquivos de save. Ao carregar, o SFS volta às fases normais. Se o plano salvo usava um deslocamento e a partida carregada já alcançou o instante da mudança, o botão **Retomar + planetas** também reaplica o deslocamento. Uma partida de antes do salto recupera o plano nas datas originais.

### Lançamento e ajustes de curso

1. Em **Rota**, escolha a estratégia. A duração da janela aparece ao lado do título. Durante a janela, o painel mostra **Fecha em**. Abaixo de 10 segundos, a duração inclui milésimos.
2. **− / +** na linha de partida mudam a data em um décimo da largura da janela e recalculam os impulsos. Dentro da janela, **Agora** fixa o instante do clique se a solução original estiver selecionada. **Melhor saída** restaura essa solução. Confira o Δv total depois de alterar a data. **Recalcular** refaz a busca a partir do horário atual. Após retroceder ou trocar o modo de astros dinâmicos, confira a posição da nave e o horário ao retomar a missão.
3. **Ajustes de curso** permite acrescentar uma queima para reencontrar o trajeto original a 25%, 50% ou 75% do primeiro trecho. A reserva inicial corresponde a 10% do Δv da solução, entre 50 e 500 m/s. O planejador a reduz ao saldo disponível dentro do limite escolhido. A correção e o aumento no custo total precisam caber nessa margem.
4. Com mais de três minutos até o encontro, use **Manobra → Corrigir curso**. Deixe a nave sem propulsão a 1× enquanto calcula. O mod usa a posição e a velocidade atuais para testar uma ou duas queimas sob a gravidade dos astros. A primeira é prevista para um minuto após o pedido. Uma nova solução substitui os ajustes futuros desse trecho e mantém os gastos anteriores. Se o total passar do teto, o mod mostra o limite e preserva o plano anterior.
5. Em dois sobrevoos seguidos, o ajuste pode mudar ligeiramente a altitude da primeira passagem para melhorar a seguinte. Confira a nova altitude em **Manobra**. A rotina de refinamento do segundo encontro depende de haver posições calculadas para os dois encontros. Em sistemas dinâmicos e voos muito longos, essa previsão pode acabar antes. Revise o próximo trecho com a curva roxa depois de cada passagem.

### Queima em um único impulso

1. Coloque a nave na órbita circular escolhida, no sentido do plano. Deixe o motor da etapa ativo, zere a potência e abra o mapa a 1×. A previsão roxa precisa alcançar a janela. Em **Rota**, dá para chegar perto da janela com os controles de −5 min ou −1 min.
2. Em **Manobra**, clique em **Armar impulso**. Na partida, o mod procura a próxima passagem compatível com a posição, a velocidade e o horário. Se já usou **Alinhar saída**, dá preferência à data alinhada. O mod pode ajustar o Δv de saída ao simular o trajeto até o primeiro encontro ou ajuste de curso. O plano das outras etapas continua sendo uma estimativa.
3. Aguarde **Impulso armado**. **T−5 s** pede ao avanço normal do SFS que pare cinco segundos antes do evento. Deixe a velocidade em 1× na execução. **Cancelar** desarma a manobra. Recolher o painel com F8 mantém o agendamento. Voltar ao editor, mudar de etapa, trocar de nave, acionar propulsão manual, alterar as peças ou recarregar a partida cancela o agendamento.
4. No horário, o mod verifica de novo a órbita e o combustível. Se estiver tudo certo, aplica a mudança de velocidade inteira na direção calculada e desconta combustível dos tanques ligados aos motores ativos. Usa o impulso específico, a dificuldade e a massa da nave. Respeita o combustível infinito se já estiver ativado no SFS. Não gira a nave nem simula o tempo de uma queima real.
5. Confira **Impulso aplicado** e a nova previsão roxa. Cada comando vale para uma etapa. Toque no solo e decolagem ficam sob controle manual. O cálculo da saída visa o próximo encontro. Os seguintes podem exigir novas correções, especialmente com astros dinâmicos.

**Sem alinhamento** pode indicar altitude, sentido ou horário incompatível com a previsão. Se a simulação de mira falhar, o mod desarma a manobra. O botão com **Estimativa** permite solicitar explicitamente o impulso aproximado do plano. Ele continua sujeito às verificações de posição, horário, velocidade e combustível. Para tentar de novo com a mira numérica, use **Alinhar saída**.

### Contador de Δv durante o voo

- O valor e a barra passam de vermelho a amarelo e verde conforme o Δv restante se aproxima de zero. Na aba **Rota**, a linha de partida mostra o Δv durante a queima. Nas outras telas e com o painel recolhido, a contagem aparece abaixo dos instrumentos. Use **Voltar** para ocultar o guia mantendo o acompanhamento da missão. Uma nova rota selecionada substitui a anterior. Trocar de nave preserva as medições separadas.
- Na primeira partida, a direção necessária muda à medida que a nave percorre a órbita. Durante a queima, siga a seta de correção e confira o ângulo em relação ao eixo +X. A posição da nave, a velocidade e o instante da leitura entram no cálculo. A indicação **Estimativa** identifica a aproximação local usada enquanto a mira numérica está indisponível.
- Para terminar uma queima parcial, volte à etapa **Partida** a 1× e zere a potência. Com mira numérica recente e a nave ainda no astro de origem, clique em **Completar queima** dentro dos dois minutos do horário da partida. O mod prevê cinco segundos de voo livre e calcula o impulso restante nesse instante. Deixe a nave sem empuxo até a execução. Uma mudança manual cancela o agendamento. A operação completa a primeira queima e consome combustível conforme as configurações do SFS.
- Em missões com dois sobrevoos livres consecutivos, a mira também tenta ajustar a saída do primeiro encontro para alcançar o segundo. Ela pode dar margem extra à passagem final para reduzir o risco de colisão. Os horários e as altitudes da tabela permanecem estimativas do plano inicial. Uma pequena diferença na saída do primeiro planeta pode mudar o segundo encontro em milhares de quilômetros. Confira a curva roxa. O verde indica proximidade da velocidade desejada naquele momento.

### Como acompanhar a queima manual

- Na primeira partida, o contador fica pronto durante toda a janela de lançamento. Ligue o motor no astro de origem para começar a medir, inclusive na aba **Rota**. A contagem continua após o fechamento se a última leitura de empuxo tiver menos de dois minutos. Nas outras etapas, a medição automática começa até dois minutos antes ou depois da manobra. **Medir agora** ativa a medição manual. **Reiniciar** zera a etapa.
- Para partidas a mais de dois minutos do horário escolhido, o mod testa o alinhamento no primeiro impulso. Se a posição e a velocidade forem compatíveis com o novo horário e o orçamento permitir, o plano acompanha o horário real da ignição. O primeiro impulso entra na conta uma vez. Caso contrário, o contador mostra **Δv +** para o gasto medido e **~** para a estimativa restante na aba **Rota**. Um impulso perpendicular consome combustível e não diminui o Δv prógrado necessário.
- Nas correções de curso, o contador desconta o vetor de empuxo e mostra o que falta corrigir nos dois eixos. Se a queima sair um pouco de lado, a seta acompanha a direção restante. A medição acompanha a etapa em execução mesmo se você estiver olhando outra etapa.
- Nas demais etapas sem mira numérica, a barra e o Δv restante usam a componente do empuxo dos motores e do RCS na direção planejada, com a massa atual da nave. Empuxo perpendicular não reduz o restante. Empuxo contrário aumenta o restante. Se ultrapassar a meta, o indicador mostra o excesso. Gravidade e arrasto ficam fora do contador.
- O contador considera as queimas compatíveis com o astro da nave, incluindo as correções em relação à estrela. O acompanhamento manual tem prioridade, seguido da queima em andamento e da etapa pendente mais próxima do horário previsto. **F8** recolhe o painel mantendo a medição na faixa de voo. Ao refazer uma correção, o plano preserva o Δv já gasto e substitui a parte pendente.

### Como usar as marcas de manobra

- As setas ao lado do nome da etapa percorrem as manobras em ordem. **Guia no mapa** mantém o tracejado da etapa selecionada. Quando a queima termina ou a etapa vence, o comando desaparece e o guia permanece mais fraco. Pressione **F8** para recolher a janela e manter a marca. Use **Voltar** para sair da tela de resultados e ocultá-la.
- O **tracejado azul** mostra a geometria planejada. Para rever uma passagem por Saturno, selecione a etapa de Saturno e use Saturno como referência. O guia mostra os arcos de entrada e saída mesmo depois do encontro. Durante a correção anterior, escolher o destino como referência também revela o arco local dele. Com a estrela como referência, aparecem os trechos de cruzeiro disponíveis. A **linha roxa** mostra a previsão da nave a partir do estado atual e depende da duração escolhida.
- O **ponto branco** marca a manobra no mapa. Ao lado dele aparece o Δv arredondado ou a indicação de sobrevoo. O painel mostra o número da etapa, o horário e o valor detalhado. A seta branca indica a direção do empuxo desde o planejamento. Ela desaparece quando a queima termina. Prógrado significa acelerar no sentido do movimento e retrógrado significa frear.
- A marca indica a posição planejada em relação ao astro da etapa. Durante uma queima com orientação ao vivo, ela acompanha a nave. Para comparar com a curva roxa da nave, selecione esse astro no referencial **Inercial** e aproxime o mapa. A marca pode ficar longe da curva quando a nave estiver em outra trajetória. A marca não move a câmera nem ativa o motor.
- **Alinhar saída** procura uma passagem pelo ponto da primeira queima com o mapa aberto, motor desligado e a nave em órbita circular perto da altitude escolhida, no sentido indicado. O cálculo usa a previsão numérica da nave e testa as passagens próximas à data selecionada dentro da janela. Aceita diferença de posição inferior a 0,25% do raio orbital e diferença de velocidade inferior a 1% da velocidade circular. Revalida o roteiro completo antes de mudar a data. **Δr** indica a distância estimada ao ponto no momento do cálculo. Refaça o alinhamento se mudar a trajetória.
- Se aparecer **Previsão curta**, aumente a duração da curva ou avance mais perto da janela. Se aparecer **Sem alinhamento**, confira a órbita de espera, o sentido e a previsão atual. Uma tentativa sem sucesso preserva o plano.
- O Δv de cada etapa é dado em m/s. **h** indica a altitude em relação ao raio de referência. O ângulo cresce no sentido anti-horário a partir do eixo +X. **V in** e **V out** são os excessos de velocidade hiperbólica relativos ao planeta.

### Corredor de lançamento

Selecione **Partida**, ative **Guia no mapa** e dê zoom no **tracejado azul**. O corredor acompanha a rota planejada e continua visível depois da ignição. O centro é transparente e as bordas aparecem num degradê cinza bem escuro, sem contorno azul. Mude o astro de referência para ver o trecho de viagem ao redor da estrela ou a aproximação no destino.

A largura estima a distância lateral que dá para corrigir com o Δv livre depois da partida. O cálculo desconta as manobras previstas e os gastos extras. Ele considera uma queima para voltar à rota e outra para igualar a velocidade no horário previsto. Com pouca margem, aproxime o mapa. Sem margem, fica só o tracejado.

Quando a nave está na faixa e no intervalo previsto para o trecho, um traço transversal compara a velocidade e o horário reais com o plano. **Verde** indica que a correção estimada cabe no orçamento. **Âmbar** indica que o cálculo não confirmou isso. A estimativa usa a gravidade do astro de cada trecho. A duração da queima e a atração dos outros corpos podem mudar o resultado.

### Janela e precisão

- **Sobrevoo** conecta os trechos de chegada e saída no mesmo periastro. A diferença de velocidade exige uma queima. A última passagem é livre. A busca rejeita curvas abaixo da atmosfera ou do relevo máximo mais 2% do raio, ou além de 85% do raio da esfera de influência.
- **Órbita** inclui a frenagem até uma órbita circular na altitude mínima com essa margem. Se houver outra parada, inclui a espera até o ponto de saída e a nova queima de escape.
- **Pouso** estima duas frenagens ideais em vácuo. A primeira leva a uma elipse que tangencia a superfície e a segunda zera a velocidade no raio nominal. Para uma parada intermediária, o modelo reserva 60 s na superfície, estima a decolagem pelo arco inverso, a circularização e a partida seguinte. O ponto de toque é geométrico. Ele não escolhe terreno seguro nem indica quando começar uma frenagem de duração finita.

Entre planetas diferentes, a busca usa transferências de Lambert de zero volta, de 12% a 190% do tempo de uma transferência de Hohmann entre os semieixos dos planetas. Sem ajustes de curso, a janela usa tempos de transferência fixos, espera orbital ajustada e até 5% de Δv adicional, respeitando o limite selecionado após a partida. Perto desse teto ou do limite de uma assistência gravitacional, a janela pode durar segundos. O avanço rápido pode atravessá-la entre quadros. Os ajustes ampliam as opções quando existe um retorno viável. Cada rodada usa uma amostra finita e pode perder soluções e janelas. A busca contínua também não garante o ótimo global.

O modelo aproxima cada encontro com cônicas emendadas. Com **Astros dinâmicos**, ele começa pelas órbitas instantâneas dos planetas. Perturbações futuras, travessias de cada sistema e erros de execução podem mudar o encontro. A estimativa deixa de fora a subida inicial desde o solo, combustível em kg, arrasto, rotação, relevo local, perdas por gravidade, duração das queimas e correções ainda não planejadas. Confira a previsão roxa antes de manobrar.

## Interface

A barra superior contém **Usar astro local** e **Orbit Maneuver**. Use **Fechar** ou **F8** para recolher o painel. A tecla **F7** continua abrindo o editor de duração.

O ícone de mira na lista identifica o astro de referência. Clique no nome para selecioná-lo ou na seta ao lado para abrir os satélites. No editor de duração, um traço claro indica o campo que recebe os números. Os interruptores de opções usam os controles nativos do SFS.

## Curva roxa na 0.8.2

Se a previsão terminar em impacto, a linha mantém pelo menos 48% de opacidade até os últimos 2% do voo restante, com o trecho final limitado a 10 minutos. A transparência chega a zero no contato previsto. O comportamento normal de fade continua nas demais trajetórias.

Durante o voo sem propulsão, o mapa preserva a curva completa enquanto ela coincide com a nave e chega um resultado parcial mais curto ou um cálculo atrasado que já diverge. Uma trajetória que termina em impacto dispensa extensões periódicas enquanto continuar compatível com o voo. O mod verifica o empuxo efetivo dos motores e do RCS para distinguir uma manobra da posição do controle de potência.

## Previsão em avanço acelerado na 0.7.7

Com a física do mod ligada e **Astros dinâmicos** desligado, o voo acelerado e a linha roxa seguem a mesma sequência de passos de gravidade. Entre dois passos, o mod calcula a posição da nave para o quadro atual e guarda o último passo completo para continuar o voo. Assim, uma mudança de FPS deixa de alterar a sequência de cálculos. A posição e a velocidade que o SFS recebe na passagem pela Lua continuam expressas em relação ao astro local.

Ao recalcular a curva, o mapa retoma o último passo completo e começa a desenhar na posição atual. Uma manobra, troca de nave, mudança da trajetória pelo jogo ou carregamento de um save interrompe a sequência. As marcas de apoastro e periastro e a duração automática continuam usando o astro local. **Astros dinâmicos** mantém o integrador próprio da versão anterior.

O teste de regressão usa o sistema Example e uma trajetória com várias passagens lunares. A solicitação foi de 3.650 dias, com avanço de 100× para 250.000×. O teste comparou novas previsões ao longo de 40 dias simulados a 30, 60 e 90 FPS e com FPS variável. O horário de impacto previsto coincidiu nas quatro execuções, inclusive ao projetar a rota na visão girante da Lua. O teste mede a consistência entre os cálculos fora do Unity. A previsão pode terminar antes do prazo solicitado por impacto ou limite de cálculo.

Passagens próximas ainda amplificam diferenças nas condições iniciais. Uma nova simulação iniciada de um save pode dar um resultado distante diferente. Em intervalos extremos, quando um único quadro exige mais passos do que o orçamento permite, o mod pode retomar o método rápido de avanço e iniciar outra sequência.

## Correções da 0.7.6

Ao carregar uma partida ou retroceder 30 segundos ou 3 minutos, o mod descarta a previsão anterior. O referencial volta ao astro local da nave restaurada, em modo inercial. A câmera do mod fica livre e o SFS controla a posição e o zoom do mapa. Se o foguete estiver na órbita da Lua, a referência volta à Lua mesmo que a nave já tivesse escapado para a órbita solar antes do retorno.

No avanço acelerado, o mod calcula o movimento da nave durante a passagem de um astro para outro e converte posição e velocidade para a nova origem. A previsão e o voo usam o mesmo método de sexta ordem nas aproximações. Isso reduz as mudanças bruscas da curva depois de uma passagem lunar. A precisão do trecho distante ainda depende das condições iniciais, especialmente em trajetórias com vários encontros próximos. Uma mudança real de rota continua atualizando a previsão.

## Correções da 0.7.5

O **Timewarp Here** guarda o horário escolhido para a nave. Ao mudar de astro, Par ou Girante, o mod procura esse horário na linha roxa da nova visão. Durante o recálculo, o ponto pode ficar oculto. Ele volta quando o horário aparece na previsão. Se o horário já passou ou ficou além do alcance calculado, escolha outro ponto na parte visível.

A previsão calcula o movimento a partir do astro local da nave e depois projeta cada amostra no referencial escolhido. Isso mantém a física independente da câmera. As marcas Ap e Pe indicam o astro local quando ele difere do centro do mapa.

Com **Astros dinâmicos** desligado, os planetas continuam nas órbitas do SFS e a nave continua sob a gravidade de vários astros. Para testar esse modo, deixe a física geral do mod ligada. Desligar a física geral devolve o controle ao SFS.

Em seis horas simuladas de voo livre em órbita baixa no sistema Example, com duração solicitada de 187 dias e a Lua como referência, a verificação da previsão não disparou recálculos desnecessários a 2.500× ou 50.000×. A previsão continuou sensível a uma alteração de 0,05 m/s. O pedido de 187 dias continua sujeito ao limite de cálculo. Os testes foram feitos fora da interface do jogo.

## Desempenho medido na 0.7.4

A atualização mantém os controles, o alcance solicitado, os passos de integração e a quantidade de pontos desenhados. Durante a previsão, o mod reaproveita a memória das curvas que já saíram do mapa. Os cálculos intermediários de gravidade dispensam as velocidades dos astros quando só precisam de suas posições. O avanço dos planetas reaproveita forças nas mesmas coordenadas quando a verificação de distância e velocidade permite. Nas aproximações, o cálculo completo continua disponível.

Comparei os cálculos da 0.7.3 e da 0.7.4 fora do Unity, com os mesmos dados do LSS 1.6 em escala realista e 58 astros gravitacionais. A tabela mostra o tempo mediano de 11 rodadas alternadas por versão, após aquecimento. Os MB indicam alocações gerenciadas por cálculo na thread medida, sem incluir a memória já reservada. Os tempos variam por computador e não medem FPS.

| Cenário | Tempo na 0.7.3 | Tempo na 0.7.4 | Alocações na 0.7.3 | Alocações na 0.7.4 |
| --- | ---: | ---: | ---: | ---: |
| Terra, previsão de 14 dias | 243,6 ms | 219,4 ms | 2,28 MB | 1,14 MB |
| Terra, atualização dos 14 dias com transição entre curvas de mesmo tamanho | 244,8 ms | 201,1 ms | 2,67 MB | 0,57 MB |
| Lua, previsão de 14 dias | 219,6 ms | 179,8 ms | 2,25 MB | 1,11 MB |
| Sol, previsão de 75 dias | 635,1 ms | 527,3 ms | 0,29 MB | 0,07 MB |

As saídas comparadas nos 15 cenários coincidiram byte a byte. Para as previsões, a comparação incluiu duração, pontos, tangentes, horários, marcadores e vértices do mapa. Os testes também cobriram a reutilização de memória entre previsões simultâneas, a atualização do início da linha e a transição entre a prévia e a curva completa.

O teste de avanço de 10 dias só dos astros apresentou mais variação. Na primeira série de 11 rodadas, a mediana subiu de 52,3 para 64,0 ms. Em uma segunda série dedicada com 41 rodadas por versão, caiu de 71,8 para 56,3 ms. O resultado em voo também depende do foguete, do sistema de astros e da carga do computador.

## Timewarp Here

Os botões de aceleração e desaceleração usam os níveis do próprio SFS, inclusive com **Astros dinâmicos** ligado. A versão 0.7.1 removeu o limite de 17.106,687…× que aparecia no sistema Example. O maior nível disponível depende do mundo e das condições de voo. O avanço automático até um ponto continua calculando a velocidade a partir do tempo restante, como no jogo.

Abra o mapa com uma nave em órbita. Clique na linha roxa e depois em **Timewarp Here**. O mod encontra o ponto mais próximo da linha desenhada e interpola o horário entre as amostras. Em voltas sobrepostas, dá preferência à passagem futura mais próxima no tempo. O marcador acompanha esse horário enquanto a previsão é atualizada. O SFS continua responsável por autorizar, interromper e encerrar o avanço. Se o horário já passou ou ficou fora da previsão, escolha outro ponto.

Com **Curva original** desligada e uma previsão válida, o clique fora da linha roxa ignora a antiga órbita da nave. Com a curva original visível, ela continua selecionável longe da linha roxa. Os ícones e as janelas de transferência mantêm a prioridade do jogo. O avanço mira um horário. Uma queima após a seleção, uma passagem pela atmosfera ou uma transição de referencial pode alterar a posição de chegada.

## Astros dinâmicos · Beta

Para experimentar em um mundo de teste, abra **F8** e ligue **Astros dinâmicos** ou **Dynamic bodies**. A opção começa desligada. Ativá-la encerra o avanço orbital em curso. As posições iniciais vêm das órbitas do mundo naquele instante. Em sistemas como Plutão–Caronte, o mod ajusta as velocidades iniciais em relação ao centro de massa do par. Isso evita que as luas mais distantes comecem com velocidades incompatíveis com a gravidade dos dois corpos. Essa correção se aplica a sistemas de satélites diretos com pelo menos duas luas e uma delas com pelo menos 5% da massa do planeta.

O Sol, os planetas e as luas passam a se atrair mutuamente. A simulação usa o centro de massa do sistema. O mapa expressa as posições em relação à estrela e as guias dos astros mostram as órbitas instantâneas aproximadas. A linha roxa usa uma cópia independente dos astros em movimento. A gravidade do foguete leva em conta a aceleração do seu referencial.

O estado dos astros fica na memória do voo. Desligar a opção, carregar uma partida, sair do mundo ou retroceder no tempo restaura as órbitas originais para aquele horário. Isso pode deslocar astros e alterar encontros. O SFS continua salvando o estado da nave normalmente. Por esse motivo, prefira um mundo separado para testar. A versão beta mantém a hierarquia original de planetas e luas. Ela não simula fusões ou colisões entre astros.

Se houver contato entre luas do mesmo planeta ou entre uma lua e seu planeta durante o avanço, o mod volta a usar as órbitas relativas do SFS naquele grupo. O conjunto continua se movendo sob a gravidade dos outros corpos. O painel mostra **SFS** junto ao nome do planeta. Essa mudança pode deslocar as luas e alterar encontros próximos. Contatos entre grupos distintos e dados inválidos ainda podem desligar **Astros dinâmicos** e acender o aviso **!**.

### Estabilidade e alcance da linha roxa

Em voo livre, o mod compara a posição e a velocidade medidas com a previsão no mesmo instante. Pequenas diferenças de sincronização entre a física e o mapa mantêm a curva atual. O início da linha acompanha o foguete e os marcadores vencidos saem da tela. Uma mudança de nave, manobra, troca de referencial ou desvio de trajetória provoca uma atualização.

Ao abrir o mapa ou durante uma queima, pode aparecer primeiro um arco curto com reticências no painel. Quando a nave volta ao voo livre, a previsão se estende em segundo plano. O modo dinâmico calcula as posições futuras dos astros em janelas sucessivas e reaproveita a memória. O ajuste de duração fica em **F8 → Duração** ou **F7**.

Nos testes externos com 58 astros do LSS 1.6 na dificuldade realista, pedimos 14 dias em órbitas circulares a 240 km de altitude. A versão 0.7.2 alcançou 3,77 dias na Terra e 5,58 dias na Lua. A 0.7.3 chegou aos 14 dias nos dois casos. Numa órbita solar de raio 170 milhões de km, a previsão passou de 31,03 para os 75 dias pedidos. O alcance depende do sistema, da trajetória e da duração solicitada.

Em um teste de 600 quadros com variação de 7 ms no instante da leitura e de 0,0002 m/s na velocidade, o mod manteve a mesma previsão. Uma correção de 0,05 m/s disparou uma nova previsão. Esses testes exercitam o código fora do Unity. O movimento visual da linha ainda precisa ser conferido no jogo.

### Sistemas solares personalizados

O mod lê os astros do mundo aberto. Ele mantém sob controle do SFS objetos sem gravidade, objetos fixos e camadas centradas no interior de outro astro. O filtro também se aplica às camadas dependentes desses objetos. A gravidade, a previsão de impacto, a lista de referências e o cálculo dos astros dinâmicos usam a mesma seleção. Os arquivos dos pacotes permanecem intactos.

No **Celestian〡RolePlay**, duas bandeiras e dois módulos de pouso ficam a cargo do jogo. Na versão anterior, o mod tratava uma bandeira como lua e detectava uma colisão com Boyka. Agora Ghaia tem 19 fontes externas de gravidade, além da gravidade local. O nome com separador vertical aparece como **Ghaia | The Green dot** na interface do mod.

| Pacote testado | Objetos carregados | Astros físicos | Objetos de cenário |
|---|---:|---:|---:|
| Celestian〡RolePlay | 24 | 20 | 4 |
| LSS 1.6 | 92 | 58 | 34 |
| Visuals Beyønd | 152 | 15 | 137 |

Os três pacotes completaram 60 dias nos testes externos com os parâmetros orbitais locais. O Celestian também foi testado nos três horários do registro de falhas, com previsões de voo orbital e de lançamento perto do solo. No LSS 1.6, o contato entre Hi'iaka e Namaka por volta do 29º dia acionou o retorno local às órbitas do SFS para os satélites de Haumea. O restante continuou dinâmico.

O filtro utiliza massa positiva e órbita com direção diferente de zero e semieixo maior superior ao raio do astro pai. A estrela central dispensa a órbita. Pacotes com várias raízes, órbitas abertas ou objetos físicos sobrepostos desde o início ainda podem ser incompatíveis.

### Comportamento em alta velocidade

O mod resolve a gravidade dentro de cada sistema de luas com passos adequados às órbitas locais. As forças entre sistemas são atualizadas em passos maiores. A aproximação entre sistemas devolve o cálculo ao método direto. A nave usa um histórico de posições e velocidades do quadro atual. A previsão usa um histórico independente em segundo plano. Em órbitas elípticas com perturbações fracas o mod combina a solução de Kepler com correções gravitacionais. Em passagens próximas, órbitas abertas e perturbações fortes, usa extrapolação de Verlet de sexta ordem.

Nos multiplicadores extremos, cada quadro pode abranger dias de voo. O custo de cálculo aumenta e a resposta do mapa pode atrasar. Se precisar de precisão para uma manobra ou aproximação, reduza o avanço com antecedência. O mod mantém os limites de segurança de voo do SFS.

## Controles de voo

- Clique na barra **N-Body** ou aperte **F8**. Para mover a barra, arraste-a com o botão esquerdo. Com o painel aberto, arraste pelo título. O painel abre para a direita a partir da borda esquerda da barra. Se faltar espaço, desloca-se para caber na tela. A posição é mantida durante a sessão.
- Em **Duração**, clique no valor ou pressione **F7**. Escolha o campo de anos, dias, horas, minutos ou segundos. Use as teclas numéricas ou o teclado na tela e confirme com **OK** ou **Enter**. **Tab** e as setas laterais mudam de campo. **C** na tela limpa todos os campos. **Voltar** descarta a edição. **Auto** ou um total de zero restaura a previsão automática.
- O ajuste manual aceita de 1 segundo a 10 anos de 365 dias. Por exemplo, para prever 7 dias e 1 hora e meia, limpe os campos, coloque 7 em Dias, 1 em Horas e 30 em Minutos. O painel mostra **7d 01:30:00**. A barra usa uma escala logarítmica para ajustes rápidos. Os botões **− / +** e cada passo da roda sobre a linha ajustam um segundo. Durante o recálculo a linha anterior pode ficar visível por alguns instantes.
- Em **Astro de referência**, o menu começa pelo sistema da nave. Em órbita solar, aparecem o Sol e os corpos que orbitam diretamente ao redor dele, em ordem de semieixo maior. Em Júpiter, aparecem Júpiter e suas luas. Uma lua sem satélites abre a lista do planeta ao qual pertence.
- Clique no **nome** para selecionar a referência sem mudar o modo de câmera. A seta **>** abre o grupo de satélites e **<** junto ao nome do astro pai sobe um nível. Navegar pelos grupos mantém a referência atual. Use a roda do mouse, arraste a lista ou mova a barra lateral. **Voltar** retorna às configurações. **Usar astro local** escolhe o astro atual da nave.
- Em **Câmera**, alterne entre **Livre** e **Seguir nave**. Ao voltar para Livre, o mod solta o rastreamento da nave preservando o enquadramento.
- **F6** ou **Referencial** alterna entre Inercial, Par e Girante. Para uma vista Terra–Lua, use Earth como centro e marque Moon como alvo de navegação. Par exibe a previsão em relação ao segundo corpo. Girante mantém o eixo do par como referência da trajetória. O botão mostra o segundo corpo. Sem alvo, a escolha recai no astro pai ou, para o Sol, no planeta local ou de partida. Se não houver nenhum deles, usa o satélite direto de maior parâmetro gravitacional. Um sistema de corpo único não tem par.
- Ao passar diretamente de um planeta para o astro central, a previsão usa o Sol como referência e a câmera passa para Livre. O mod preserva o enquadramento e o zoom. Isso não ocorre na passagem da Lua para a Terra, na chegada a um planeta nem ao trocar de nave. Em sistemas personalizados, o astro central ocupa o lugar do Sol.
- **Fade gradual** reduz o brilho conforme o tempo previsto. **Marcadores** controla os rótulos. **Shift+F7** alterna a curva nativa. **Shift+F8** liga ou desliga o mod. Os avisos de esfera de influência continuam ocultos com o mod ligado.

## Idioma e verificação

A interface acompanha os 21 idiomas oficiais desta versão do SFS. Para idiomas personalizados desconhecidos, usa inglês. Os nomes dos astros dependem da tradução do sistema carregado. As unidades e atalhos usam abreviações.

A barra recolhida tem uma seta à esquerda e o nome centralizado. Em 1920 × 1080, a barra ocupa cerca de 273 × 35 pixels e a janela ocupa 364 × 455 pixels. A interface encolhe quando o espaço é menor. O mod captura arrasto e zoom sobre o painel nas câmeras de voo e do mapa. A câmera continua disponível fora do painel.

Testes externos cobriram 861 entradas de tradução, a seleção do horário em três escalas, os controles e os cálculos orbitais. No sistema Example, a diferença máxima de posição dos 40 astros após um dia ficou abaixo de 1 m em relação a um cálculo direto com passos de 10 s. Foram testados os níveis de 10.000× a 25.000.000× da biblioteca local do jogo, com intervalos equivalentes a quadros de 1/60 s. Em uma órbita baixa da Terra a diferença da nave em relação ao RK4 foi de cerca de 1,47 m após um dia. Esses testes comparam métodos numéricos. A taxa de quadros e o comportamento da interface no Unity ainda precisam de confirmação em voo.

## Como interpretar a linha

O cálculo prevê voo livre a partir do estado atual da nave. Ignora empuxo futuro, arrasto e relevo. O impacto usa o raio médio. A aproximação usa a menor distância amostrada no intervalo. As ferramentas de transferência do SFS continuam utilizando aproximações de dois corpos.

O modo Auto usa até seis períodos estimados ou uma janela de transferência para escapes. O máximo selecionável é de 3.650 dias. Em caso de impacto ou de limite de cálculo, a aba informa a duração calculada e a duração pedida. O integrador executa até 48.000 passos da nave por previsão completa e guarda até 12.600 amostras. A linha usa até 24.000 vértices, com mais detalhe perto da nave. O avanço dos astros também tem um limite de trabalho, que depende da órbita mais rápida e do número de corpos. Em avanços extremos a previsão pode atrasar e a curva original reaparecer temporariamente.

No teste externo com os 40 astros de Example, uma órbita solar a 9,2 milhões de km do Sol alcançou os 10 anos. Em uma órbita baixa a cerca de 40 km da superfície da Terra do jogo, o painel indicaria **Limite +3,81 d / 14 d**. Órbitas curtas exigem mais passos por dia. Esses resultados medem a cobertura do cálculo, sem garantir a precisão de encontros distantes.

A versão 0.5.1 interpola a linha entre as posições e velocidades calculadas e suaviza a troca de previsões pelo mesmo instante de voo. Esses ajustes de desenho não alteram o movimento do foguete. A fluidez no jogo depende da máquina, do horizonte solicitado e do avanço do tempo.

## Física e limites

- Os cálculos de sexta ordem podem consumir mais CPU durante encontros próximos. Os astros mantêm as órbitas do SFS por padrão. O modo dinâmico combina passos de quarta e sexta ordem. Foguetes não exercem atração sobre outros foguetes ou sobre astros.
- Em tempo real, a gravidade local do SFS recebe a contribuição dos outros astros e a compensação da aceleração do referencial. O mod tenta novamente após erros temporários e verifica se a física precisa ser reativada após uma transição.
- O círculo SOI é ocultado visualmente. O jogo ainda usa essas regiões para trocar coordenadas, carregar objetos e processar encontros.
- O avanço acelerado N-Body é experimental e vale para o foguete controlado em órbita. O SFS assume em estados inválidos, determinadas aproximações à atmosfera e intervalos que excedem os limites de processamento. O avanço admite até 8.192 passos da nave por quadro com astros dinâmicos ligados ou desligados.
- Sistemas personalizados precisam ter uma raiz comum e órbitas elípticas para a previsão. A compatibilidade com outros mods depende dos métodos que modificam.

## Instalação e restauração

Com o jogo fechado, confira os dois arquivos em `Spaceflight Simulator Game\Mods\SFSNBody`. Para voltar a uma versão anterior, use o ZIP que você guardou e substitua os arquivos na mesma pasta. Evite manter duas cópias da DLL no diretório `Mods`. A troca de versão não desfaz manobras já salvas pelo jogo.

## Desenvolvimento

Use o PowerShell com o SDK .NET instalado. Na raiz do repositório, execute `.\SFSNBody\Build.ps1 -Test`. Para uma instalação diferente, acrescente `-GameDir "D:\caminho\Spaceflight Simulator Game"`. O script usa as bibliotecas locais e prepara a DLL e o ícone em `SFSNBody\bin\SFSNBody`. A instalação é separada.

Use `.\SFSNBody\Build.ps1 -TestPacks` para incluir os pacotes locais em Custom Solar Systems. Esse teste usa os parâmetros orbitais dos arquivos do pacote, sem carregar texturas ou abrir uma partida. Para simular 60 dias em cada cenário de pacote, defina a variável de ambiente SFS_PACK_EXTENDED como 1.

Na 0.8.10, os testes conferem se o degradê mantém o centro transparente e chega a um cinza de intensidade 20/255 sobre o fundo preto nos modos de cor linear e gama.

Na 0.8.9, os testes conferem o alinhamento do corredor com o tracejado na saída, na viagem e na aproximação, a resposta ao Δv disponível e o aviso para uma nave na posição certa com velocidade invertida.

Os testes da 0.8.8 cobrem também as duas extremidades da janela, a medição na aba Rota, o primeiro impulso em uma partida ajustada, o gasto com empuxo lateral e os limites de posição e velocidade do corredor Terra–Marte.

Os testes da 0.8.7 cobrem a leitura do ícone local, a indicação de empuxo, as queimas com horários próximos em astros diferentes e a repetição de ajustes após uma queima parcial.

Os testes externos também verificam a rota Terra → Vênus → Vênus, os arcos locais de Saturno, os ajustes numéricos em voo, a persistência do gasto, o contador em segundo plano, as cores da barra, repetição e cancelamento da busca, uma partida manual Terra → Vênus → Mercúrio com cinco atrasos de quadro, a rota Terra → Vênus → Marte → Vênus → Terra, o limite personalizado, o cálculo de combustível, a mira numérica, a proteção contra impulso repetido, assinaturas, aceleração, transições de referência, condições para retomada da física, passo de integração, queimas, contador de Δv, janelas com e sem ajustes, datas de parada do avanço, correções de curso, guias de órbita, limites de Δv, sobrevoo por Júpiter, retomada da missão por mundo, reposicionamento dos planetas, restauração das fases, impacto, escape e projeção girante. Foram usados os 40 corpos de Example. Eles não executam o Unity, os patches do Harmony, o carregamento de uma partida, o débito real nos tanques ou a interface do mapa. Essas verificações ainda dependem de um voo no jogo.

A versão 0.3 também foi testada em 12 cenários de passagem lunar com duas descrições da mesma trajetória. A maior diferença entre as curvas calculadas foi inferior a 0,01 mm. Essa medida verifica a conversão de coordenadas, sem estimar o erro do voo real. Em caso de falha, procure [SFSNBody] em %USERPROFILE%\AppData\LocalLow\Stef Morojna\Spaceflight Simulator\Player.log.



