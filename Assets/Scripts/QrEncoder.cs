using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// 外部ライブラリなしで QR コードを作るクラス
// （バイト形式・誤り訂正レベル M／L・バージョン1〜10。URLなら200文字くらいまで）
public static class QrEncoder
{
  public enum Level { L, M }

  // (誤り訂正コード語数/ブロック, グループ1のブロック数, グループ1のデータ語数, グループ2のブロック数, グループ2のデータ語数)
  static readonly int[,] TableL = {
    {0,0,0,0,0},
    {7,1,19,0,0},{10,1,34,0,0},{15,1,55,0,0},{20,1,80,0,0},{26,1,108,0,0},
    {18,2,68,0,0},{20,2,78,0,0},{24,2,97,0,0},{30,2,116,0,0},{18,2,68,2,69},
  };
  static readonly int[,] TableM = {
    {0,0,0,0,0},
    {10,1,16,0,0},{16,1,28,0,0},{26,1,44,0,0},{18,2,32,0,0},{24,2,43,0,0},
    {16,4,27,0,0},{18,4,31,0,0},{22,2,38,2,39},{22,3,36,2,37},{26,4,43,1,44},
  };
  static readonly int[][] Align = {
    new int[0], new int[0], new[]{6,18}, new[]{6,22}, new[]{6,26}, new[]{6,30}, new[]{6,34},
    new[]{6,22,38}, new[]{6,24,42}, new[]{6,26,46}, new[]{6,28,50},
  };
  static readonly int[] Remainder = { 0, 0, 7, 7, 7, 7, 7, 0, 0, 0, 0 };

  static readonly int[] Exp = new int[512];
  static readonly int[] Log = new int[256];

  static QrEncoder()
  {
    int x = 1;
    for (int i = 0; i < 255; i++)
    {
      Exp[i] = x; Log[x] = i;
      x <<= 1;
      if ((x & 0x100) != 0) x ^= 0x11D;
    }
    for (int i = 255; i < 512; i++) Exp[i] = Exp[i - 255];
  }

  static int GMul(int a, int b) => (a == 0 || b == 0) ? 0 : Exp[Log[a] + Log[b]];

  static int[] RsGenerator(int n)
  {
    var g = new List<int> { 1 };
    for (int i = 0; i < n; i++)
    {
      var ng = new int[g.Count + 1];
      for (int j = 0; j < g.Count; j++)
      {
        ng[j] ^= g[j];
        ng[j + 1] ^= GMul(g[j], Exp[i]);
      }
      g = new List<int>(ng);
    }
    return g.ToArray();
  }

  static int[] RsEc(List<int> data, int n)
  {
    var g = RsGenerator(n);
    var res = new int[data.Count + n];
    for (int i = 0; i < data.Count; i++) res[i] = data[i];
    for (int i = 0; i < data.Count; i++)
    {
      int c = res[i];
      if (c == 0) continue;
      for (int j = 1; j < g.Length; j++) res[i + j] ^= GMul(g[j], c);
    }
    var ec = new int[n];
    Array.Copy(res, data.Count, ec, 0, n);
    return ec;
  }

  /// <summary>文字列から QR コードの模様（true = 黒）を作る</summary>
  public static bool[,] Encode(string text, Level level = Level.M)
  {
    var data = Encoding.UTF8.GetBytes(text);
    var table = level == Level.L ? TableL : TableM;
    int v = 1, cap = 0, ecN = 0, b1 = 0, d1 = 0, b2 = 0, d2 = 0, ccBits = 8;
    for (v = 1; v <= 10; v++)
    {
      ecN = table[v, 0]; b1 = table[v, 1]; d1 = table[v, 2]; b2 = table[v, 3]; d2 = table[v, 4];
      cap = b1 * d1 + b2 * d2;
      ccBits = v < 10 ? 8 : 16;
      if (4 + ccBits + 8 * data.Length <= cap * 8) break;
    }
    if (v > 10) throw new ArgumentException("QRコードにするには文字が長すぎます: " + text.Length + "文字");

    // ビット列
    var bits = new List<int>();
    void Put(int val, int n) { for (int i = n - 1; i >= 0; i--) bits.Add((val >> i) & 1); }
    Put(4, 4);
    Put(data.Length, ccBits);
    foreach (var b in data) Put(b, 8);
    int term = Math.Min(4, cap * 8 - bits.Count);
    Put(0, term);
    while (bits.Count % 8 != 0) bits.Add(0);
    var cw = new List<int>();
    for (int i = 0; i < bits.Count; i += 8)
    {
      int c = 0;
      for (int j = 0; j < 8; j++) c = (c << 1) | bits[i + j];
      cw.Add(c);
    }
    int[] pad = { 0xEC, 0x11 };
    for (int k = 0; cw.Count < cap; k++) cw.Add(pad[k % 2]);

    // ブロックに分けて誤り訂正
    var blocks = new List<List<int>>();
    int p = 0;
    for (int i = 0; i < b1; i++) { blocks.Add(cw.GetRange(p, d1)); p += d1; }
    for (int i = 0; i < b2; i++) { blocks.Add(cw.GetRange(p, d2)); p += d2; }
    var ecs = new List<int[]>();
    foreach (var bl in blocks) ecs.Add(RsEc(bl, ecN));
    var final = new List<int>();
    int maxLen = Math.Max(d1, d2);
    for (int i = 0; i < maxLen; i++)
      foreach (var bl in blocks) if (i < bl.Count) final.Add(bl[i]);
    for (int i = 0; i < ecN; i++)
      foreach (var e in ecs) final.Add(e[i]);

    int size = 17 + 4 * v;
    var M = new bool[size, size];
    var F = new bool[size, size]; // 決まった模様の場所

    void SetF(int r, int c, bool val) { M[r, c] = val; F[r, c] = true; }

    void Finder(int r, int c)
    {
      for (int dr = -1; dr <= 7; dr++)
        for (int dc = -1; dc <= 7; dc++)
        {
          int rr = r + dr, cc = c + dc;
          if (rr < 0 || rr >= size || cc < 0 || cc >= size) continue;
          bool inside = dr >= 0 && dr <= 6 && dc >= 0 && dc <= 6;
          bool on = inside && (dr == 0 || dr == 6 || dc == 0 || dc == 6 || (dr >= 2 && dr <= 4 && dc >= 2 && dc <= 4));
          SetF(rr, cc, on);
        }
    }
    Finder(0, 0); Finder(0, size - 7); Finder(size - 7, 0);
    for (int i = 8; i < size - 8; i++) { SetF(6, i, i % 2 == 0); SetF(i, 6, i % 2 == 0); }
    foreach (var r in Align[v])
      foreach (var c in Align[v])
      {
        if ((r < 9 && c < 9) || (r < 9 && c > size - 10) || (r > size - 10 && c < 9)) continue;
        for (int dr = -2; dr <= 2; dr++)
          for (int dc = -2; dc <= 2; dc++)
            SetF(r + dr, c + dc, Math.Max(Math.Abs(dr), Math.Abs(dc)) != 1);
      }
    SetF(size - 8, 8, true);
    for (int i = 0; i < 9; i++) { F[8, i] = true; F[i, 8] = true; }
    for (int i = 0; i < 8; i++) { F[8, size - 1 - i] = true; F[size - 1 - i, 8] = true; }
    if (v >= 7)
      for (int i = 0; i < 6; i++)
        for (int j = 0; j < 3; j++) { F[i, size - 11 + j] = true; F[size - 11 + j, i] = true; }

    // データを置く
    var dbits = new List<int>();
    foreach (var c in final) for (int i = 7; i >= 0; i--) dbits.Add((c >> i) & 1);
    for (int i = 0; i < Remainder[v]; i++) dbits.Add(0);
    int idx = 0; bool up = true;
    for (int col = size - 1; col > 0; col -= 2)
    {
      if (col == 6) col--;
      for (int k = 0; k < size; k++)
      {
        int r = up ? size - 1 - k : k;
        for (int cc = 0; cc < 2; cc++)
        {
          int c = col - cc;
          if (F[r, c]) continue;
          M[r, c] = idx < dbits.Count && dbits[idx] == 1;
          idx++;
        }
      }
      up = !up;
    }

    // いちばん読み取りやすいマスクを選ぶ
    bool[,] best = null; int bestPenalty = int.MaxValue;
    for (int m = 0; m < 8; m++)
    {
      var X = ApplyMask(M, F, size, m, level, v);
      int pen = Penalty(X, size);
      if (pen < bestPenalty) { bestPenalty = pen; best = X; }
    }
    return best;
  }

  static bool MaskBit(int m, int r, int c)
  {
    switch (m)
    {
      case 0: return (r + c) % 2 == 0;
      case 1: return r % 2 == 0;
      case 2: return c % 3 == 0;
      case 3: return (r + c) % 3 == 0;
      case 4: return (r / 2 + c / 3) % 2 == 0;
      case 5: return (r * c) % 2 + (r * c) % 3 == 0;
      case 6: return ((r * c) % 2 + (r * c) % 3) % 2 == 0;
      default: return ((r + c) % 2 + (r * c) % 3) % 2 == 0;
    }
  }

  static bool[,] ApplyMask(bool[,] M, bool[,] F, int size, int m, Level level, int v)
  {
    var X = (bool[,])M.Clone();
    for (int r = 0; r < size; r++)
      for (int c = 0; c < size; c++)
        if (!F[r, c] && MaskBit(m, r, c)) X[r, c] = !X[r, c];

    // 形式情報
    int d = ((level == Level.L ? 1 : 0) << 3) | m;
    int rem = d << 10;
    for (int i = 14; i >= 10; i--) if ((rem & (1 << i)) != 0) rem ^= 0x537 << (i - 10);
    int f = ((d << 10) | rem) ^ 0x5412;
    for (int i = 0; i < 15; i++)
    {
      bool bit = ((f >> i) & 1) == 1;
      if (i < 6) X[i, 8] = bit;
      else if (i == 6) X[7, 8] = bit;
      else if (i == 7) X[8, 8] = bit;
      else if (i == 8) X[8, 7] = bit;
      else X[8, 14 - i] = bit;
      if (i < 8) X[8, size - 1 - i] = bit;
      else X[size - 15 + i, 8] = bit;
    }
    X[size - 8, 8] = true;

    // バージョン情報（7以上）
    if (v >= 7)
    {
      int vb = v << 12, r2 = vb;
      for (int i = 17; i >= 12; i--) if ((r2 & (1 << i)) != 0) r2 ^= 0x1F25 << (i - 12);
      vb |= r2;
      for (int i = 0; i < 18; i++)
      {
        bool bit = ((vb >> i) & 1) == 1;
        X[i / 3, size - 11 + i % 3] = bit;
        X[size - 11 + i % 3, i / 3] = bit;
      }
    }
    return X;
  }

  static int Penalty(bool[,] X, int size)
  {
    int p = 0;
    for (int pass = 0; pass < 2; pass++)
    {
      for (int a = 0; a < size; a++)
      {
        int run = 1;
        for (int b = 1; b < size; b++)
        {
          bool cur = pass == 0 ? X[a, b] : X[b, a];
          bool prev = pass == 0 ? X[a, b - 1] : X[b - 1, a];
          if (cur == prev) run++;
          else { if (run >= 5) p += run - 2; run = 1; }
        }
        if (run >= 5) p += run - 2;
        // 1:1:3:1:1 のパターン
        for (int b = 0; b + 10 < size; b++)
        {
          bool Get(int k) => pass == 0 ? X[a, b + k] : X[b + k, a];
          bool p1 = Get(0) && !Get(1) && Get(2) && Get(3) && Get(4) && !Get(5) && Get(6) && !Get(7) && !Get(8) && !Get(9) && !Get(10);
          bool p2 = !Get(0) && !Get(1) && !Get(2) && !Get(3) && Get(4) && !Get(5) && Get(6) && Get(7) && Get(8) && !Get(9) && Get(10);
          if (p1) p += 40;
          if (p2) p += 40;
        }
      }
    }
    for (int r = 0; r < size - 1; r++)
      for (int c = 0; c < size - 1; c++)
        if (X[r, c] == X[r + 1, c] && X[r, c] == X[r, c + 1] && X[r, c] == X[r + 1, c + 1]) p += 3;
    int dark = 0;
    foreach (var b in X) if (b) dark++;
    p += (int)(Math.Abs(dark * 100.0 / (size * size) - 50) / 5) * 10;
    return p;
  }

  /// <summary>QR コードの画像を作る（まわりに白い余白つき）</summary>
  public static Texture2D EncodeToTexture(string text, int pixelsPerModule = 10, int margin = 4, Level level = Level.M)
  {
    var m = Encode(text, level);
    int n = m.GetLength(0);
    int size = (n + margin * 2) * pixelsPerModule;
    var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
    var px = new Color32[size * size];
    var white = new Color32(255, 255, 255, 255);
    var black = new Color32(0, 0, 0, 255);
    for (int y = 0; y < size; y++)
      for (int x = 0; x < size; x++)
      {
        int mr = (size - 1 - y) / pixelsPerModule - margin; // テクスチャは下から上なので上下を反転
        int mc = x / pixelsPerModule - margin;
        bool on = mr >= 0 && mr < n && mc >= 0 && mc < n && m[mr, mc];
        px[y * size + x] = on ? black : white;
      }
    tex.SetPixels32(px);
    tex.Apply(false);
    return tex;
  }
}
