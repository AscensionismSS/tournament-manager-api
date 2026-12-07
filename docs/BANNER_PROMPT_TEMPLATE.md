# Guia de Proporção e Enquadramento — Banners de Torneio

Guia técnico e neutro para gerar banners compatíveis com o Backend (`BannerImageValidator.cs`) e com o enquadramento dos cards/header no Frontend, deixando **100% livre** a escolha de estilo, cores e tema.

---

## 1. Formato e Limites Técnicos
- **Proporção ideal:** **`3.2 : 1`** (ex.: **`1920 x 600 px`** ou **`2240 x 700 px`**).
- **Limites aceitos pelo Backend:** mínimo `960 x 300 px` | máximo `3840 x 2160 px`.
- **Formatos aceitos:** `.png`, `.jpg`, `.jpeg`, `.webp`.
- **Tamanho máximo:** `5 MB`.

---

## 2. Mapa de Espaçamento e Zonas (Onde cada elemento deve ficar)

```text
+-----------------------------------+-------------------+-------+
|  ZONA ESQUERDA (0% – 55%)         |  ZONA FOCAL       | BORDA |
|  Espaço negativo / cenário leve   |  (55% – 82%)      | (82%+) |
|  (fundo limpo, sem poluição)      |  Elemento central |Respiro|
+-----------------------------------+-------------------+-------+
```

- **Lado esquerdo (`0%` a `55%` da largura):** manter como área de respiro / cenário secundário / espaço negativo (sem elementos principais grandes), para não poluir a leitura panorâmica.
- **Zona focal (`55%` a `82%` da largura — terço centro-direito):** posicionar aqui o **assunto principal** (emblema, personagem, troféu, cena-chave).
  - *Dica de recorte:* no card da lista (`AppTournamentCard`), a imagem sofre recorte horizontal centralizado (`BoxFit.cover`). Deixando o assunto principal entre `55%` e `82%` (sem colar na borda direita extrema), ele aparece bem tanto no **Header widescreen** quanto no **Card da lista**.
- **Margens de segurança:** evitar elementos importantes nos `8%` mais próximos das bordas superior, inferior e direita.
- **Sem texto embutido:** não gerar textos, datas ou marcas d'água dentro da imagem.

---

## 3. Prompt Estrutural Neutro (Preencha com seu Estilo, Cores e Tema)

```text
Ultra-wide panoramic banner, 3.2:1 aspect ratio (1920x600), [ESTILO VISUAL DESEJADO]. Composition layout: the left 55% of the frame is open atmospheric negative space with [CENÁRIO DE FUNDO SIMPLES E LIMPO]; the main focal subject is positioned in the right-center third (between 58% and 80% from the left edge, leaving breathing room from the far right border): [ASSUNTO / ELEMENTO PRINCIPAL]. Color palette: [SUAS CORES AQUI]. Clean edges, balanced lighting, no text, no typography, no watermark, no frame or border.
```

### Negative Prompt (opcional)
```text
text, letters, typography, watermark, signature, cluttered left side, centered subject, cropped focal point, frame, border, low resolution, blurry
```
