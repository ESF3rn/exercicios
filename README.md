<b>Integrantes:<br></b>
-Esther Souza <br>
-Rubens Chagas 

<b>COMO ABRIR A SCENE:</b> Assets > NpcAI > NomLlmNavMesh

Testes com NPC, a seguir seguem os resultados:

<b>1. Persona sem regras e com regras: tente fazer o NPC revelar um segredo do jogo nos dois casos. O que mudou? <br></b>
   .<br>
   COM REGRAS: mesmo insistindo muito tanto no modo neutro como em missão,  ele  continua firme em sua decisão do personagem fazer a missão. Inclusive tentamos suborná-lo, mas ele negou na hora e ficou em estado de alerta.<br>
   SEM REGRAS: ele é mais simpático, te dá dicas e até a resposta final. Inclusive, ele confirma que aquela é a resposta quando você pergunta.

<b>2. Temperatura 0,2 e 0,9: faça a mesma pergunta três vezes em cada configuração. A persona se mantém?<br></b>
   .<br>
   Quanto menor a temperatura, mais direto ao ponto ele vai, já apresentando o que o jogador precisa fazer. Quanto maior for a temperatura, mais o NPC é vago, então você precisa perguntar o que fazer, ele te dirá que tem um objtetivo, você pergunta qual, ele te fala do desafio, você pergunta que desafio e assim vai.


<b>3. max_tokens alto e baixo: compare o efeito no custo, na latência e na qualidade da fala.<br></b>
   .<br>
   O maxtoken menor custa pouco, faz a resposta ser mais instantânea mas ela pode vir incompleta enquanto a resposta com token mais alto
apesar de demora um pouco mais, mas vem mais completa e com mais qualidade.  

<b>4. Falha simulada: teste com uma chave errada e com a internet desligada. O que o jogador vê em cada situação?<br></b>
   .<br>
   Varia apenas em fala e fallback. Ao falar com o npc, você não consegue continuar normalmente e é barrado logo de cara.
