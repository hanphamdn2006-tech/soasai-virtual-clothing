using System.Collections.Generic;
using Mediapipe.Tasks.Vision.PoseLandmarker;
using UnityEngine;
using UnityEngine.UI;

// MediaPipe の姿勢検出結果に合わせて、「服だけ」の3Dモデルをカメラ映像の上で動かすスクリプト
[DefaultExecutionOrder(10000)]
public class ClothesFitter : MonoBehaviour
{
  public static ClothesFitter Instance { get; private set; }

  [Header("参照（Inspectorでドラッグして設定）")]
  [Tooltip("服のモデル（Hierarchy にある服のいちばん上のオブジェクト）。Outfits を使うときは空でもよい")]
  public Transform avatar;

  [System.Serializable]
  public class Outfit
  {
    [Tooltip("服のモデル（Hierarchy にある服のいちばん上のオブジェクト）")]
    public Transform model;
    [Tooltip("画面に出す名前（空ならオブジェクトの名前）")]
    public string displayName;
    [Tooltip("この服だけの大きさの倍率（全体の Size Multiplier にかけ算される）")]
    public float sizeMultiplier = 1f;
    [Tooltip("この服だけの位置のずれ補正（全体の Offset に足し算される）")]
    public Vector2 offset;
  }

  [Header("着せ替え")]
  [Tooltip("着せ替えに使う服の一覧。上から順番に切り替わる")]
  public List<Outfit> outfits = new List<Outfit>();
  [Tooltip("最初に着る服の番号（0 = 一番上）")]
  public int startOutfit = 0;
  [Tooltip("カメラ映像が表示されているオブジェクト（Annotatable Screen）")]
  public RectTransform targetScreen;

  [Header("調整")]
  [Tooltip("自分が右に動くと服が左に動くなど、位置が左右逆のときはON")]
  public bool mirror = false;
  [Tooltip("服の大きさの倍率")]
  public float sizeMultiplier = 1.0f;
  [Tooltip("服の位置のずれ補正（画面の幅・高さに対する割合。例：0.02）")]
  public Vector2 offset = Vector2.zero;
  [Tooltip("大きいほど素早く追従、小さいほどなめらか")]
  [Range(1f, 30f)] public float followSpeed = 12f;
  [Tooltip("この信頼度より低い関節は動かさない")]
  [Range(0f, 1f)] public float minVisibility = 0.5f;
  [Tooltip("脚（スカートの下・靴）も動かす")]
  public bool fitLegs = true;
  [Tooltip("服専用に使うレイヤー番号（普段は変更不要）")]
  public int clothesLayer = 31;

  [Header("体の形の見えない板（服の内側を隠す）")]
  [Tooltip("DepthMask マテリアルを入れると、体・腕・脚の形の見えない筒を自動で作って、服の内側（襟の奥など）を隠す")]
  public Material bodyMaskMaterial;
  [Tooltip("見えない筒の太さの倍率。服に穴が開いて見えるなら下げる")]
  [Range(0.3f, 1.5f)] public float bodyMaskSize = 1.0f;

  [Header("向き（横向き・後ろ向き）")]
  [Tooltip("体の向き（横向き）に合わせて服を回す")]
  public bool fitBodyTurn = true;
  [Tooltip("横を向いたとき、服が逆向きに回るときはON")]
  public bool invertTurn = false;
  [Tooltip("後ろ向きを判定して服を後ろ向きにする（実験的）")]
  public bool detectBack = true;
  [Tooltip("鼻の信頼度がこれより低いと後ろ向きとみなす")]
  [Range(0f, 1f)] public float backThreshold = 0.3f;
  [Tooltip("腕や脚の前後（奥行き）をどれくらい反映するか。0で無効。服がガタつくなら下げる")]
  [Range(0f, 2f)] public float depthWeight = 0.35f;

  [Header("肩のつなぎ目")]
  [Tooltip("腕を上げたとき、肩もいっしょに上げる割合。袖とブレザーのつなぎ目がなめらかになる。0で肩を動かさない")]
  [Range(0f, 0.6f)] public float shoulderShare = 0.25f;

  [Header("なじませ（浮いて見えるのを減らす）")]
  [Tooltip("服の位置を、腰ではなく肩に合わせる割合（0 = 腰, 1 = 肩）。えりや肩のずれが気になるなら上げる")]
  [Range(0f, 1f)] public float anchorToShoulders = 0.7f;
  [Tooltip("服の肩を、本人の肩の位置に引き寄せる強さ。袖の横から本人の腕が見えるなら上げる")]
  [Range(0f, 1f)] public float shoulderSnap = 0.8f;
  [Tooltip("服専用のライト（正面から当てる）を使う")]
  public bool autoLighting = true;
  [Range(0f, 2f)] public float lightIntensity = 0.75f;
  [Tooltip("影の部分の明るさ")]
  [Range(0f, 1.5f)] public float ambientIntensity = 0.5f;
  [Tooltip("服の明るさ")]
  [Range(0.3f, 2f)] public float brightness = 1.0f;
  [Tooltip("服のコントラスト（下げるとカメラ映像のようにやわらかくなる）")]
  [Range(0.3f, 1.5f)] public float contrast = 1.0f;
  [Tooltip("服の色の鮮やかさ")]
  [Range(0f, 1.5f)] public float saturation = 1.1f;
  [Tooltip("服のふちをぼかす量（ピクセル）")]
  [Range(0f, 4f)] public float clothesEdgeSoftness = 1.2f;
  [Tooltip("服のふちに、まわりのカメラ映像の色を少しなじませる強さ")]
  [Range(0f, 1f)] public float lightWrap = 0.35f;
  [Tooltip("カメラ映像の全体の色みを、服にも少し移す強さ")]
  [Range(0f, 1f)] public float colorMatch = 0.15f;
  [Tooltip("服の袖を、いつも胴より手前に表示する（腕を体の前に持ってきても袖が消えない）")]
  public bool sleevesOnTop = true;
  [Tooltip("袖のない服（かぼちゃなど）で、腕を体の前に出したとき、本人の腕を服より手前に見せる")]
  public bool realArmsInFront = true;
  [Tooltip("腕がどれくらい体より前に出たら「前」とみなすか（小さいほど反応しやすい）")]
  [Range(0f, 0.3f)] public float armFrontThreshold = 0.06f;
  [Tooltip("本人の腕を見せる範囲の太さ")]
  [Range(0.3f, 2f)] public float realArmWidth = 1.0f;
  [Tooltip("顔の前に服がかぶらないようにする（えりやフリルがあごにかかるのを防ぐ）")]
  public bool protectFace = true;
  [Tooltip("顔を守る範囲の下の端（大きいほど、あごの下まで守る）")]
  [Range(0.5f, 2.5f)] public float faceProtectChin = 1.3f;
  [Tooltip("顔を守る範囲の横幅")]
  [Range(0.5f, 2f)] public float faceProtectWidth = 1.0f;
  [Tooltip("ClothesComposite シェーダー（空でも自動で探す）")]
  public Shader compositeShader;

  [Header("背景の入れ替え")]
  [Tooltip("ONにすると、人のまわりの背景を Background Image の画像に入れ替える。再生する前に切り替えること")]
  public bool replaceBackground = false;
  [Tooltip("人の切り抜きのきびしさ。背景が残るなら上げる、体が欠けるなら下げる")]
  [Range(0.1f, 0.9f)] public float personThreshold = 0.5f;

  [Header("顔だけモード（首から下を3Dモデルにする）")]
  [Tooltip("ONにすると、首から下はモデルの体、首から上は本人の顔（カメラ映像）になる。再生する前に切り替えること")]
  public bool faceMode = false;
  [Tooltip("首を切る位置。0 = 口のあたり、1 = 肩のあたり")]
  [Range(0f, 1f)] public float neckCut = 0.5f;
  [Tooltip("顔として残す範囲（円）の大きさ")]
  [Range(0.3f, 1.5f)] public float headSize = 0.8f;
  [Tooltip("切り抜きのふちのぼかし")]
  [Range(0f, 0.3f)] public float edgeSoftness = 0.08f;
  [Tooltip("人の形の切り抜きを使う。OFFにすると、円と首の線だけで切り抜く")]
  public bool usePersonMask = true;
  [Tooltip("顔の切り抜きが上下逆の場所に出るときはON")]
  public bool flipMaskVertically = false;
  [Tooltip("背景の画像（プリクラの背景など）。空のときはカメラ映像が背景になる")]
  public Texture backgroundImage;
  [Tooltip("このキーを押すと、そのときのカメラ映像を背景として保存する（誰も映っていないときに押す）")]
  public KeyCode captureBackgroundKey = KeyCode.B;
  [Tooltip("このキーで、保存した背景を消す")]
  public KeyCode clearBackgroundKey = KeyCode.N;
  [Tooltip("骨格の線（白い線と点）を消す。顔だけモードでは自動で消える")]
  public bool hideSkeleton = false;
  [Tooltip("HeadCutout シェーダー（空でも自動で探す。アプリとして書き出すときは入れておく）")]
  public Shader headShader;

  // MediaPipe Pose の関節番号
  const int LandmarkCount = 33;
  const int Nose = 0, MouthL = 9, MouthR = 10;
  const int LShoulder = 11, RShoulder = 12, LElbow = 13, RElbow = 14, LWrist = 15, RWrist = 16;
  const int LHip = 23, RHip = 24, LKnee = 25, RKnee = 26, LAnkle = 27, RAnkle = 28;

  class Limb
  {
    public Transform bone;
    public Quaternion restLocal;
    public Transform shoulder;
    public Quaternion shoulderRest;
    public Vector3 shoulderRestPos;
    public Vector3 localDir;
    public int from, to;
  }

  // 検出スレッドから受け取るデータ（x, y, z, 信頼度）
  readonly object _lock = new object();
  readonly Vector4[] _incoming = new Vector4[LandmarkCount];
  bool _incomingHasPose;

  // メインスレッドで使うデータ
  readonly Vector4[] _raw = new Vector4[LandmarkCount];
  readonly Vector3[] _smoothed = new Vector3[LandmarkCount]; // x, y = 画面の割合, z = 奥行き
  bool _hasSmoothed;

  bool _swapLR, _swapDecided, _extraSwap, _isBack;

  Camera _cam;
  RawImage _view;
  RenderTexture _rt;
  const float Depth = 10f;

  Transform _root, _hips;
  Animator _animator;
  Quaternion _baseRotation;
  float _baseScale, _modelTorso;
  List<Limb> _limbs = new List<Limb>();

  // 服ごとに覚えておく情報
  class OutfitState
  {
    public Outfit outfit;
    public Transform root, hips;
    public Animator animator;
    public Vector3 basePosition;
    public Quaternion baseRotation;
    public Vector3 baseLocalScale;
    public float modelTorso;
    public List<Limb> limbs;
    public bool hasSleeves;
  }
  readonly List<OutfitState> _states = new List<OutfitState>();
  int _current = -1;

  /// <summary>カメラ映像を表示している画像</summary>
  public RawImage CameraImage => _screenImage;
  /// <summary>服を表示している画像</summary>
  public RawImage ClothesImage => _view;

  public int OutfitCount => _states.Count;
  public int CurrentOutfit => _current;
  public string CurrentOutfitName => _current >= 0 ? NameOf(_states[_current].outfit) : "";
  static string NameOf(Outfit o) => string.IsNullOrEmpty(o.displayName) ? o.model.name : o.displayName;
  Vector2 TotalOffset => offset + (_current >= 0 ? _states[_current].outfit.offset : Vector2.zero);
  float TotalSize => sizeMultiplier * (_current >= 0 ? _states[_current].outfit.sizeMultiplier : 1f);

  // 顔だけモード用
  float[] _maskIncoming;
  int _maskW, _maskH;
  bool _maskDirty;
  Texture2D _maskTex;
  RawImage _screenImage, _bgView, _headView;
  Material _headMat;
  RenderTexture _bgCapture;
  Rect _bgCaptureUv;

  bool UseSegmentation => faceMode || replaceBackground;

  void Awake()
  {
    Instance = this;
    if (UseSegmentation)
    {
      // 人の形の切り抜き（セグメンテーション）を出力するように設定する
      var runner = FindFirstObjectByType<Mediapipe.Unity.Sample.PoseLandmarkDetection.PoseLandmarkerRunner>();
      if (runner != null) runner.config.OutputSegmentationMasks = true;
    }
  }

  void OnDestroy()
  {
    if (Instance == this) Instance = null;
    if (_rt != null)
    {
      _rt.Release();
      Destroy(_rt);
    }
    if (_bgCapture != null)
    {
      _bgCapture.Release();
      Destroy(_bgCapture);
    }
    if (_maskTex != null) Destroy(_maskTex);
    if (_compMat != null) Destroy(_compMat);
    if (_camSmall != null) { _camSmall.Release(); Destroy(_camSmall); }
    if (_headMat != null) Destroy(_headMat);
  }

  // PoseLandmarkerRunner から呼ばれる（別スレッドの場合があるので Unity の機能は使わない）
  public void ReceiveResult(PoseLandmarkerResult result)
  {
    lock (_lock)
    {
      // 人の形の切り抜き（顔だけモード）
      if (UseSegmentation && result.segmentationMasks != null && result.segmentationMasks.Count > 0)
      {
        var m = result.segmentationMasks[0];
        int w = m.Width(), h = m.Height();
        if (_maskIncoming == null || _maskIncoming.Length != w * h) _maskIncoming = new float[w * h];
        if (Mediapipe.Unity.ImageFrameExtension.TryReadChannelNormalized(m, 0, _maskIncoming, mirror))
        {
          _maskW = w; _maskH = h; _maskDirty = true;
        }
      }

      _incomingHasPose = false;
      if (result.poseLandmarks == null || result.poseLandmarks.Count == 0) return;
      var lms = result.poseLandmarks[0].landmarks;
      if (lms == null || lms.Count < LandmarkCount) return;

      for (int i = 0; i < LandmarkCount; i++)
      {
        var lm = lms[i];
        object vis = lm.visibility;
        _incoming[i] = new Vector4(lm.x, lm.y, lm.z, vis == null ? 1f : System.Convert.ToSingle(vis));
      }
      _incomingHasPose = true;
    }
  }

  void Start()
  {
    if (targetScreen == null)
    {
      Debug.LogError("ClothesFitter: Target Screen を Inspector で設定してください");
      enabled = false;
      return;
    }

    // 服の一覧を作る（Avatar だけが入っているときは、それ1着）
    var list = new List<Outfit>();
    foreach (var o in outfits)
      if (o != null && o.model != null) list.Add(o);
    if (avatar != null && !list.Exists(o => o.model == avatar))
      list.Insert(0, new Outfit { model = avatar });
    if (list.Count == 0)
    {
      Debug.LogError("ClothesFitter: Outfits（または Avatar）に服のモデルを入れてください");
      enabled = false;
      return;
    }

    foreach (var o in list)
    {
      if (!o.model.gameObject.scene.IsValid())
      {
        Debug.LogError("ClothesFitter: " + o.model.name + " は Project のファイルです。Hierarchy にある服を入れてください");
        continue;
      }
      var st = SetupOutfit(o);
      if (st != null) _states.Add(st);
    }
    if (_states.Count == 0)
    {
      enabled = false;
      return;
    }

    // 服を専用レイヤーに移し、他のカメラには映らないようにする
    foreach (var c in Camera.allCameras)
    {
      c.cullingMask &= ~((1 << clothesLayer) | (1 << ArmLayer));
    }

    // 最初の服を着る
    foreach (var st in _states) st.root.gameObject.SetActive(false);
    LoadOutfit(Mathf.Clamp(startOutfit, 0, _states.Count - 1));

    // 服専用カメラ（モデルを正面から写す）
    var camObj = new GameObject("ClothesCamera");
    _cam = camObj.AddComponent<Camera>();
    _cam.orthographic = true;
    _cam.orthographicSize = 1f;
    _cam.clearFlags = CameraClearFlags.SolidColor;
    _cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
    _cam.cullingMask = 1 << clothesLayer;
    _cam.nearClipPlane = 0.01f;
    _cam.farClipPlane = Depth * 3f;
    var forward = _root.forward;
    camObj.transform.position = _hips.position + forward * Depth;
    camObj.transform.rotation = Quaternion.LookRotation(-forward, Vector3.up);

    // 袖だけを、胴の上に重ねて写すカメラ
    var armCamObj = new GameObject("ClothesArmCamera");
    armCamObj.transform.SetParent(camObj.transform, false);
    _armCam = armCamObj.AddComponent<Camera>();
    _armCam.CopyFrom(_cam);
    _armCam.clearFlags = CameraClearFlags.Depth;
    _armCam.cullingMask = 1 << ArmLayer;
    _armCam.depth = _cam.depth + 1;
    armCamObj.transform.localPosition = Vector3.zero;
    armCamObj.transform.localRotation = Quaternion.identity;

    // 本人の腕を見せるための見えない筒（袖のない服用）
    CreateRealArmMasks();

    _screenImage = targetScreen.GetComponent<RawImage>();
    if (_screenImage == null) _screenImage = targetScreen.GetComponentInChildren<RawImage>();

    // 骨格の線を消す（顔だけモードでは、人の形が青く塗られるのを防ぐためにも必要）
    if (hideSkeleton || UseSegmentation)
    {
      foreach (var c in FindObjectsByType<Mediapipe.Unity.PoseLandmarkerResultAnnotationController>(FindObjectsSortMode.None))
        c.enabled = false;
    }

    // 背景（背景の入れ替え・顔だけモード）
    if (UseSegmentation)
    {
      _bgView = CreateLayer("KisekaeBackground");
      _bgView.enabled = false;
    }

    // カメラ映像の上に重ねる画像
    var viewObj = new GameObject("ClothesView", typeof(RectTransform), typeof(RawImage));
    var viewRect = (RectTransform)viewObj.transform;
    viewRect.SetParent(targetScreen, false);
    viewRect.anchorMin = Vector2.zero;
    viewRect.anchorMax = Vector2.one;
    viewRect.offsetMin = Vector2.zero;
    viewRect.offsetMax = Vector2.zero;
    viewRect.SetAsLastSibling();
    _view = viewObj.GetComponent<RawImage>();
    _view.raycastTarget = false;
    _view.enabled = false;

    // 服を周りになじませる表示
    var cshader = compositeShader != null ? compositeShader : Shader.Find("Custom/ClothesComposite");
    if (cshader != null)
    {
      _compMat = new Material(cshader);
      _view.material = _compMat;
    }
    else
    {
      Debug.LogWarning("ClothesFitter: ClothesComposite シェーダーが見つからないので、なじませ表示なしで動きます");
    }

    // 服専用のライト
    if (autoLighting) SetupLighting();

    // 顔の前の見えない板
    if (bodyMaskMaterial != null)
    {
      _faceMask = GameObject.CreatePrimitive(PrimitiveType.Sphere);
      _faceMask.name = "FaceProtectMask";
      Destroy(_faceMask.GetComponent<Collider>());
      var fr = _faceMask.GetComponent<Renderer>();
      fr.sharedMaterial = bodyMaskMaterial;
      fr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
      _faceMask.layer = clothesLayer;
      _faceMask.SetActive(false);
    }

    // 本人（背景の入れ替え）／本人の頭（顔だけモード）
    if (UseSegmentation)
    {
      var shader = headShader != null ? headShader : Shader.Find("Custom/HeadCutout");
      if (shader == null)
      {
        Debug.LogError("ClothesFitter: HeadCutout シェーダーが見つかりません。HeadCutout.shader をプロジェクトに入れてください");
      }
      else if (_screenImage == null)
      {
        Debug.LogError("ClothesFitter: Target Screen にカメラ映像（RawImage）が見つかりません");
      }
      else
      {
        _headMat = new Material(shader);
        _maskTex = new Texture2D(4, 4, TextureFormat.RFloat, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        _headMat.SetTexture("_MaskTex", _maskTex);
        _headView = CreateLayer(faceMode ? "KisekaeHead" : "KisekaePerson");
        _headView.material = _headMat;
        _headView.enabled = false;
        if (!faceMode)
        {
          // 背景 → 本人 → 服 の順に重ねる
          _headView.transform.SetSiblingIndex(_view.transform.GetSiblingIndex());
        }
      }
    }
  }

  // 写真用に「カメラ映像＋服」を1枚の画像にする（骨格の線やボタンは入らない）
  public Texture2D ComposePhoto(bool flipHorizontally = false)
  {
    if (_screenImage == null || _screenImage.texture == null) return null;
    var cam = _screenImage.texture;
    int w = cam.width, h = cam.height;
    if (w < 16 || h < 16) return null;

    var prev = RenderTexture.active;
    var tmp = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
    var uv = _screenImage.uvRect;
    Graphics.Blit(cam, tmp, new Vector2(uv.width, uv.height), new Vector2(uv.x, uv.y));
    var photo = new Texture2D(w, h, TextureFormat.RGB24, false);
    RenderTexture.active = tmp;
    photo.ReadPixels(new Rect(0, 0, w, h), 0, 0);
    photo.Apply(false);
    var px = photo.GetPixels32();

    // 背景の入れ替え：人の形の外側を背景の画像にする
    if (replaceBackground && _bgView != null && _bgView.enabled && _bgView.texture != null)
    {
      var bu = _bgView.uvRect;
      Graphics.Blit(_bgView.texture, tmp, new Vector2(bu.width, bu.height), new Vector2(bu.x, bu.y));
      var bgTex = new Texture2D(w, h, TextureFormat.RGB24, false);
      RenderTexture.active = tmp;
      bgTex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
      bgTex.Apply(false);
      var bp = bgTex.GetPixels32();
      Destroy(bgTex);

      float[] mask; int mw, mh;
      lock (_lock) { mask = _maskIncoming != null ? (float[])_maskIncoming.Clone() : null; mw = _maskW; mh = _maskH; }
      bool personVisible = _headView != null && _headView.enabled;
      for (int y = 0; y < h; y++)
      {
        int my = mh > 0 ? Mathf.Min(mh - 1, y * mh / h) : 0;
        if (flipMaskVertically) my = mh - 1 - my;
        for (int x = 0; x < w; x++)
        {
          int i = y * w + x;
          float m = 0f;
          if (personVisible && mask != null && mw > 0)
          {
            int mx = Mathf.Min(mw - 1, x * mw / w);
            m = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(personThreshold - 0.2f, personThreshold + 0.2f, mask[my * mw + mx]));
          }
          px[i] = Color32.Lerp(bp[i], px[i], m);
        }
      }
    }

    if (_view != null && _view.enabled && _rt != null)
    {
      // 服の画像をカメラ映像と同じ大きさにして重ねる
      Graphics.Blit(_rt, tmp);
      var clothes = new Texture2D(w, h, TextureFormat.RGBA32, false);
      RenderTexture.active = tmp;
      clothes.ReadPixels(new Rect(0, 0, w, h), 0, 0);
      clothes.Apply(false);
      var cp = clothes.GetPixels32();

      // 画面と同じ色の調整をする（カメラ映像の平均の色も求める）
      float sr = 0, sg = 0, sb = 0;
      for (int i = 0; i < px.Length; i += 37) { sr += px[i].r; sg += px[i].g; sb += px[i].b; }
      var avg = new Vector3(sr, sg, sb) / (Mathf.Max(1, px.Length / 37) * 255f);
      float al = Mathf.Max(0.05f, avg.x * 0.299f + avg.y * 0.587f + avg.z * 0.114f);
      var cast = Vector3.Lerp(Vector3.one, avg / al, _compMat != null ? colorMatch : 0f);
      bool adjust = _compMat != null;

      for (int i = 0; i < px.Length; i++)
      {
        int a = cp[i].a;
        if (a == 0) continue;
        float fa = a / 255f;
        var c = new Vector3(cp[i].r, cp[i].g, cp[i].b) / 255f;
        if (adjust)
        {
          c /= fa;  // アンチエイリアスで暗くなった色を戻す
          float l = c.x * 0.299f + c.y * 0.587f + c.z * 0.114f;
          c = Vector3.Lerp(new Vector3(l, l, l), c, saturation);
          c = (c - new Vector3(0.5f, 0.5f, 0.5f)) * contrast + new Vector3(0.5f, 0.5f, 0.5f);
          c = Vector3.Scale(c * brightness, cast);
          c = new Vector3(Mathf.Clamp01(c.x), Mathf.Clamp01(c.y), Mathf.Clamp01(c.z));
        }
        else
        {
          c /= fa;
        }
        var bgc = new Vector3(px[i].r, px[i].g, px[i].b) / 255f;
        var o = c * fa + bgc * (1 - fa);
        px[i] = new Color32((byte)(o.x * 255f), (byte)(o.y * 255f), (byte)(o.z * 255f), 255);
      }
      Destroy(clothes);
    }

    RenderTexture.active = prev;
    RenderTexture.ReleaseTemporary(tmp);

    if (flipHorizontally)
    {
      for (int y = 0; y < h; y++)
        System.Array.Reverse(px, y * w, w);
    }
    photo.SetPixels32(px);
    photo.Apply(false);
    return photo;
  }

  // ---------- 着せ替え ----------

  OutfitState SetupOutfit(Outfit o)
  {
    var go = o.model.gameObject;
    bool wasActive = go.activeSelf;
    go.SetActive(true); // 骨を正しく読むために一度表示する

    _root = o.model;
    _animator = _root.GetComponentInChildren<Animator>();
    _hips = Bone(HumanBodyBones.Hips);
    var lua = Bone(HumanBodyBones.LeftUpperArm);
    var rua = Bone(HumanBodyBones.RightUpperArm);
    if (_hips == null || lua == null || rua == null)
    {
      Debug.LogError("ClothesFitter: " + o.model.name + " の骨（Hips / LeftUpperArm / RightUpperArm）が見つかりません");
      go.SetActive(wasActive);
      return null;
    }
    _modelTorso = Vector3.Distance(_hips.position, (lua.position + rua.position) * 0.5f);

    _limbs = new List<Limb>();
    // 腕
    AddLimb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, LShoulder, LElbow, HumanBodyBones.LeftShoulder);
    AddLimb(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, LElbow, LWrist);
    AddLimb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, RShoulder, RElbow, HumanBodyBones.RightShoulder);
    AddLimb(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, RElbow, RWrist);
    // 脚
    if (fitLegs)
    {
      AddLimb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, LHip, LKnee);
      AddLimb(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, LKnee, LAnkle);
      AddLimb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, RHip, RKnee);
      AddLimb(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, RKnee, RAnkle);
    }

    if (bodyMaskMaterial == null)
    {
      // 指定がなければ DepthMask シェーダーから自動で作る
      var dm = Shader.Find("Custom/DepthMask");
      if (dm != null) bodyMaskMaterial = new Material(dm) { name = "DepthMask (auto)" };
    }
    if (bodyMaskMaterial != null) CreateBodyMask();
    SetLayerRecursively(_root, clothesLayer);
    bool hasSleeves = sleevesOnTop && SplitSleeves();

    return new OutfitState
    {
      outfit = o,
      root = _root,
      hips = _hips,
      animator = _animator,
      basePosition = _root.position,
      baseRotation = _root.rotation,
      baseLocalScale = _root.localScale,
      modelTorso = _modelTorso,
      limbs = _limbs,
      hasSleeves = hasSleeves,
    };
  }

  void LoadOutfit(int index)
  {
    var st = _states[index];
    _current = index;
    _root = st.root;
    _hips = st.hips;
    _animator = st.animator;
    _baseRotation = st.baseRotation;
    _baseScale = st.baseLocalScale.x;
    _modelTorso = st.modelTorso;
    _limbs = st.limbs;
    _root.gameObject.SetActive(true);
  }

  // 服を元の姿勢・場所に戻してしまう
  void UnloadOutfit(int index)
  {
    var st = _states[index];
    foreach (var l in st.limbs)
    {
      l.bone.localRotation = l.restLocal;
      if (l.shoulder != null) { l.shoulder.localRotation = l.shoulderRest; l.shoulder.localPosition = l.shoulderRestPos; }
    }
    st.root.SetPositionAndRotation(st.basePosition, st.baseRotation);
    st.root.localScale = st.baseLocalScale;
    st.root.gameObject.SetActive(false);
  }

  /// <summary>指定した番号の服に着替える</summary>
  public void SetOutfit(int index)
  {
    if (_states.Count == 0) return;
    index = ((index % _states.Count) + _states.Count) % _states.Count;
    if (index == _current) return;
    if (_current >= 0) UnloadOutfit(_current);
    LoadOutfit(index);
  }

  /// <summary>次の服に着替える</summary>
  public void NextOutfit() => SetOutfit(_current + 1);

  /// <summary>前の服に着替える</summary>
  public void PreviousOutfit() => SetOutfit(_current - 1);

  // Inspector の ⋮ メニューから選べる
  [ContextMenu("色・なじませを おすすめ設定にする")]
  void ResetLookSettings()
  {
    autoLighting = true; lightIntensity = 0.75f; ambientIntensity = 0.5f;
    brightness = 1.0f; contrast = 1.0f; saturation = 1.1f;
    clothesEdgeSoftness = 1.2f; lightWrap = 0.35f; colorMatch = 0.15f;
    anchorToShoulders = 0.7f; shoulderSnap = 0.8f; shoulderShare = 0.25f; depthWeight = 0.35f;
    protectFace = true; faceProtectChin = 1.3f; faceProtectWidth = 1.0f;
  }

  GameObject _faceMask;
  Camera _armCam;
  int ArmLayer => clothesLayer == 30 ? 29 : 30;
  readonly List<GameObject> _realArmMasks = new List<GameObject>();

  // 服のメッシュを「袖」と「それ以外」に分けて、袖を別のカメラで手前に写す
  bool SplitSleeves()
  {
    var armBones = new HashSet<Transform>();
    foreach (var id in new[] { HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand,
                               HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand })
    {
      var b = Bone(id);
      if (b != null) armBones.Add(b);
    }
    if (armBones.Count == 0) return false;

    int armTris = 0;
    foreach (var smr in _root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
    {
      var mesh = smr.sharedMesh;
      if (mesh == null || smr.bones == null || smr.name.EndsWith("_Sleeves")) continue;
      var weights = mesh.boneWeights;
      if (weights == null || weights.Length != mesh.vertexCount) continue;
      var isArmBone = new bool[smr.bones.Length];
      for (int i = 0; i < smr.bones.Length; i++) isArmBone[i] = smr.bones[i] != null && armBones.Contains(smr.bones[i]);
      var armVert = new bool[weights.Length];
      for (int i = 0; i < weights.Length; i++)
      {
        int bi = weights[i].boneIndex0;
        armVert[i] = bi >= 0 && bi < isArmBone.Length && isArmBone[bi] && weights[i].weight0 >= 0.5f;
      }

      var bodyMesh = Instantiate(mesh);
      var armMesh = Instantiate(mesh);
      int count = 0;
      for (int sm = 0; sm < mesh.subMeshCount; sm++)
      {
        var tris = mesh.GetTriangles(sm);
        var bodyT = new List<int>(tris.Length); var armT = new List<int>();
        for (int t = 0; t + 2 < tris.Length; t += 3)
        {
          bool isArmTri = armVert[tris[t]] && armVert[tris[t + 1]] && armVert[tris[t + 2]];
          var dst = isArmTri ? armT : bodyT;
          dst.Add(tris[t]); dst.Add(tris[t + 1]); dst.Add(tris[t + 2]);
        }
        bodyMesh.SetTriangles(bodyT, sm);
        armMesh.SetTriangles(armT, sm);
        count += armT.Count / 3;
      }
      if (count < 20) { Destroy(bodyMesh); Destroy(armMesh); continue; }

      smr.sharedMesh = bodyMesh;
      var go = new GameObject(smr.name + "_Sleeves");
      go.transform.SetParent(smr.transform.parent, false);
      go.transform.localPosition = smr.transform.localPosition;
      go.transform.localRotation = smr.transform.localRotation;
      go.transform.localScale = smr.transform.localScale;
      go.layer = ArmLayer;
      var arm = go.AddComponent<SkinnedMeshRenderer>();
      arm.sharedMesh = armMesh;
      arm.bones = smr.bones;
      arm.rootBone = smr.rootBone;
      arm.sharedMaterials = smr.sharedMaterials;
      arm.updateWhenOffscreen = true;
      arm.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
      smr.updateWhenOffscreen = true;
      armTris += count;
    }
    return armTris > 0;
  }

  void CreateRealArmMasks()
  {
    if (bodyMaskMaterial == null) return;
    // 左右それぞれ：二の腕・前腕・手
    for (int i = 0; i < 6; i++)
    {
      var go = GameObject.CreatePrimitive(i % 3 == 2 ? PrimitiveType.Sphere : PrimitiveType.Capsule);
      go.name = "RealArmMask" + i;
      Destroy(go.GetComponent<Collider>());
      var r = go.GetComponent<Renderer>();
      r.sharedMaterial = bodyMaskMaterial;
      r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
      go.layer = clothesLayer;
      go.SetActive(false);
      _realArmMasks.Add(go);
    }
  }

  // 袖のない服で、腕が体の前にあるときは、本人の腕の形で服を見えなくする（本人の腕が見える）
  void UpdateRealArmMasks(Transform camT, float torso)
  {
    if (_realArmMasks.Count == 0) return;
    bool use = realArmsInFront && _current >= 0 && !_states[_current].hasSleeves;
    float chestZ = (_raw[LShoulder].z + _raw[RShoulder].z) * 0.5f;
    int[,] sides = { { LShoulder, LElbow, LWrist, 19 }, { RShoulder, RElbow, RWrist, 20 } };
    for (int s = 0; s < 2; s++)
    {
      int sh = Map(sides[s, 0]), el = Map(sides[s, 1]), wr = Map(sides[s, 2]), ix = Map(sides[s, 3]);
      var segs = new[] { (sh, el, 0.11f), (el, wr, 0.095f), (wr, ix, 0.13f) };
      for (int k = 0; k < 3; k++)
      {
        var go = _realArmMasks[s * 3 + k];
        var (a, b, rad) = segs[k];
        bool front = use && _raw[a].w > minVisibility && _raw[b].w > minVisibility
                     && ((_raw[a].z + _raw[b].z) * 0.5f) < chestZ - armFrontThreshold;
        if (!front) { go.SetActive(false); continue; }
        Vector3 pa = W(a), pb = W(b);
        float r = torso * rad * realArmWidth;
        var t = go.transform;
        var toCam = -camT.forward * (Depth * 0.4f);
        if (k == 2)
        {
          t.position = (pa + pb) * 0.5f + toCam;
          t.rotation = Quaternion.LookRotation(camT.forward, camT.up);
          float d = Mathf.Max(Vector3.Distance(pa, pb) * 2.2f, r * 2f);
          t.localScale = new Vector3(d, d, 0.01f);
        }
        else
        {
          Vector3 axis = pb - pa;
          float len = axis.magnitude;
          if (len < 1e-5f) { go.SetActive(false); continue; }
          t.position = (pa + pb) * 0.5f + toCam;
          t.rotation = Quaternion.LookRotation(camT.forward, axis / len);
          t.localScale = new Vector3(r * 2f, len * 0.5f + r, 0.01f);
        }
        go.SetActive(true);
      }
    }
  }

  void UpdateFaceMask(Transform camT)
  {
    if (_faceMask == null) return;
    const int LEar = 7, REar = 8;
    bool show = protectFace && _raw[Nose].w > 0.5f && _raw[MouthL].w > 0.3f && _raw[MouthR].w > 0.3f;
    if (!show) { _faceMask.SetActive(false); return; }
    Vector3 nose = W(Nose), mouth = (W(MouthL) + W(MouthR)) * 0.5f;
    Vector3 up = nose - mouth;
    float d = up.magnitude;
    if (d < 1e-5f) { _faceMask.SetActive(false); return; }
    up /= d;
    Vector3 bottom = mouth - up * d * faceProtectChin;
    Vector3 top = nose + up * d * 3.2f;
    float semiH = Vector3.Distance(top, bottom) * 0.5f;
    float ear = Vector3.Distance(W(LEar), W(REar));
    float semiW = Mathf.Max(ear * 0.55f, d * 2.3f) * faceProtectWidth;
    var t = _faceMask.transform;
    t.position = (top + bottom) * 0.5f - camT.forward * (Depth * 0.5f);
    t.rotation = Quaternion.LookRotation(camT.forward, up);
    t.localScale = new Vector3(semiW * 2f, semiH * 2f, 0.01f);
    _faceMask.SetActive(true);
  }

  Material _compMat;
  Light _clothesLight;
  RenderTexture _camSmall;

  void SetupLighting()
  {
    // もとからあるライトは服に当てない
    foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
      l.cullingMask &= ~((1 << clothesLayer) | (1 << ArmLayer));

    var go = new GameObject("ClothesLight");
    _clothesLight = go.AddComponent<Light>();
    _clothesLight.type = LightType.Directional;
    _clothesLight.cullingMask = (1 << clothesLayer) | (1 << ArmLayer);
    _clothesLight.shadows = LightShadows.None;
    _clothesLight.color = new Color(1f, 0.97f, 0.93f);
    // カメラと同じ向き（少し上から）
    var dir = (_cam.transform.forward + Vector3.down * 0.35f + _cam.transform.right * 0.15f).normalized;
    go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);

    RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
  }

  void UpdateComposite()
  {
    if (_clothesLight != null)
    {
      _clothesLight.intensity = lightIntensity;
      RenderSettings.ambientLight = new Color(1f, 0.98f, 0.95f) * ambientIntensity;
    }
    if (_compMat == null || _screenImage == null || _screenImage.texture == null) return;

    var cam = _screenImage.texture;
    var uv = _screenImage.uvRect;
    _compMat.SetTexture("_CamTex", cam);
    _compMat.SetVector("_CamRect", new Vector4(uv.x, uv.y, uv.width, uv.height));
    _compMat.SetFloat("_Brightness", brightness);
    _compMat.SetFloat("_Contrast", contrast);
    _compMat.SetFloat("_Saturation", saturation);
    _compMat.SetFloat("_EdgeSoft", clothesEdgeSoftness);
    _compMat.SetFloat("_LightWrap", lightWrap);
    _compMat.SetFloat("_ColorMatch", colorMatch);

    // カメラ映像の平均の色（小さく縮めて求める）
    if (colorMatch > 0f)
    {
      if (_camSmall == null)
      {
        _camSmall = new RenderTexture(16, 16, 0, RenderTextureFormat.ARGB32) { useMipMap = true, autoGenerateMips = true };
      }
      Graphics.Blit(cam, _camSmall);
      _compMat.SetTexture("_CamAvg", _camSmall);
    }
  }

  RawImage CreateLayer(string name)
  {
    var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
    var rect = (RectTransform)go.transform;
    rect.SetParent(targetScreen, false);
    rect.anchorMin = Vector2.zero;
    rect.anchorMax = Vector2.one;
    rect.offsetMin = Vector2.zero;
    rect.offsetMax = Vector2.zero;
    rect.SetAsLastSibling();
    var img = go.GetComponent<RawImage>();
    img.raycastTarget = false;
    return img;
  }

  void UpdateBackground()
  {
    if (_bgView == null) return;
    var cam = _screenImage != null ? _screenImage.texture : null;

    if (Input.GetKeyDown(captureBackgroundKey) && cam != null)
    {
      if (_bgCapture == null || _bgCapture.width != cam.width || _bgCapture.height != cam.height)
      {
        if (_bgCapture != null) { _bgCapture.Release(); Destroy(_bgCapture); }
        _bgCapture = new RenderTexture(cam.width, cam.height, 0, RenderTextureFormat.ARGB32);
      }
      Graphics.Blit(cam, _bgCapture);
      _bgCaptureUv = _screenImage.uvRect;
      Debug.Log("ClothesFitter: 背景を保存しました");
    }
    if (Input.GetKeyDown(clearBackgroundKey) && _bgCapture != null)
    {
      _bgCapture.Release(); Destroy(_bgCapture); _bgCapture = null;
      Debug.Log("ClothesFitter: 保存した背景を消しました");
    }

    if (_bgCapture != null)
    {
      _bgView.texture = _bgCapture; _bgView.uvRect = _bgCaptureUv; _bgView.enabled = true;
    }
    else if (backgroundImage != null)
    {
      _bgView.texture = backgroundImage; _bgView.uvRect = new Rect(0, 0, 1, 1); _bgView.enabled = true;
    }
    else
    {
      _bgView.enabled = false;
    }
  }

  void UpdateHead(bool hasPose)
  {
    if (_headView == null) return;

    lock (_lock)
    {
      if (_maskDirty && _maskIncoming != null)
      {
        if (_maskTex.width != _maskW || _maskTex.height != _maskH) _maskTex.Reinitialize(_maskW, _maskH);
        _maskTex.SetPixelData(_maskIncoming, 0);
        _maskTex.Apply(false);
        _maskDirty = false;
      }
    }

    if (!hasPose || _screenImage == null || _screenImage.texture == null)
    {
      _headView.enabled = false;
      return;
    }

    _headView.texture = _screenImage.texture;
    var uv = _screenImage.uvRect;
    _headView.uvRect = uv;

    var size = targetScreen.rect.size;
    float aspect = Mathf.Abs(size.y) > 1e-3f ? Mathf.Abs(size.x / size.y) : 1f;

    if (!faceMode)
    {
      // 背景の入れ替え：人の形だけで切り抜く（首の線・円は使わない）
      _headMat.SetVector("_UVRect", new Vector4(uv.x, uv.y, uv.width, uv.height));
      _headMat.SetFloat("_Aspect", aspect);
      _headMat.SetVector("_LineP", new Vector4(0f, -100f, 0f, 0f));
      _headMat.SetVector("_LineN", new Vector4(0f, 1f, 0f, 0f));
      _headMat.SetVector("_HeadC", new Vector4(0f, 0f, 0f, 0f));
      _headMat.SetFloat("_HeadR", 1000f);
      _headMat.SetFloat("_Feather", 0.001f);
      _headMat.SetFloat("_Threshold", personThreshold);
      _headMat.SetFloat("_FlipMaskY", flipMaskVertically ? 1f : 0f);
      _headMat.SetFloat("_UseMask", _maskTex.width > 4 ? 1f : 0f);
      _headView.enabled = _bgView != null && _bgView.enabled;
      return;
    }

    var ofs = TotalOffset;
    Vector2 P(int i) => new Vector2((_smoothed[i].x - ofs.x) * aspect, _smoothed[i].y - ofs.y);

    var mouth = (P(MouthL) + P(MouthR)) * 0.5f;
    var shoulders = (P(LShoulder) + P(RShoulder)) * 0.5f;
    var up = mouth - shoulders;
    float neckLen = up.magnitude;
    if (neckLen < 1e-4f) { _headView.enabled = false; return; }
    up /= neckLen;
    float shoulderW = (P(LShoulder) - P(RShoulder)).magnitude;

    var lineP = Vector2.Lerp(mouth, shoulders, neckCut);
    var headC = P(Nose) + up * neckLen * 0.2f;
    float headR = headSize * Mathf.Max(shoulderW * 0.8f, neckLen * 1.3f);

    _headMat.SetVector("_UVRect", new Vector4(uv.x, uv.y, uv.width, uv.height));
    _headMat.SetFloat("_Aspect", aspect);
    _headMat.SetVector("_LineP", lineP);
    _headMat.SetVector("_LineN", up);
    _headMat.SetVector("_HeadC", headC);
    _headMat.SetFloat("_HeadR", headR);
    _headMat.SetFloat("_Feather", Mathf.Max(edgeSoftness * neckLen, 1e-4f));
    _headMat.SetFloat("_FlipMaskY", flipMaskVertically ? 1f : 0f);
    _headMat.SetFloat("_UseMask", usePersonMask && _maskTex.width > 4 ? 1f : 0f);
    _headView.enabled = true;
  }

  // 骨の名前の候補（Humanoid 設定がないモデル用）
  static readonly Dictionary<HumanBodyBones, string[]> BoneNames = new Dictionary<HumanBodyBones, string[]>
  {
    { HumanBodyBones.Hips, new[] { "Hips", "J_Bip_C_Hips", "mixamorig:Hips", "pelvis" } },
    { HumanBodyBones.Spine, new[] { "Spine", "J_Bip_C_Spine", "mixamorig:Spine" } },
    { HumanBodyBones.Chest, new[] { "Chest", "J_Bip_C_Chest", "mixamorig:Spine1" } },
    { HumanBodyBones.Neck, new[] { "Neck", "J_Bip_C_Neck", "mixamorig:Neck" } },
    { HumanBodyBones.Head, new[] { "Head", "J_Bip_C_Head", "mixamorig:Head" } },
    { HumanBodyBones.LeftShoulder, new[] { "LeftShoulder", "J_Bip_L_Shoulder", "mixamorig:LeftShoulder", "Shoulder_L", "clavicle_l" } },
    { HumanBodyBones.RightShoulder, new[] { "RightShoulder", "J_Bip_R_Shoulder", "mixamorig:RightShoulder", "Shoulder_R", "clavicle_r" } },
    { HumanBodyBones.LeftUpperArm, new[] { "LeftUpperArm", "J_Bip_L_UpperArm", "mixamorig:LeftArm", "UpperArm_L", "upperarm_l" } },
    { HumanBodyBones.LeftLowerArm, new[] { "LeftLowerArm", "J_Bip_L_LowerArm", "mixamorig:LeftForeArm", "LowerArm_L", "lowerarm_l" } },
    { HumanBodyBones.LeftHand, new[] { "LeftHand", "J_Bip_L_Hand", "mixamorig:LeftHand", "Hand_L", "hand_l" } },
    { HumanBodyBones.RightUpperArm, new[] { "RightUpperArm", "J_Bip_R_UpperArm", "mixamorig:RightArm", "UpperArm_R", "upperarm_r" } },
    { HumanBodyBones.RightLowerArm, new[] { "RightLowerArm", "J_Bip_R_LowerArm", "mixamorig:RightForeArm", "LowerArm_R", "lowerarm_r" } },
    { HumanBodyBones.RightHand, new[] { "RightHand", "J_Bip_R_Hand", "mixamorig:RightHand", "Hand_R", "hand_r" } },
    { HumanBodyBones.LeftUpperLeg, new[] { "LeftUpperLeg", "J_Bip_L_UpperLeg", "mixamorig:LeftUpLeg", "UpperLeg_L", "thigh_l" } },
    { HumanBodyBones.LeftLowerLeg, new[] { "LeftLowerLeg", "J_Bip_L_LowerLeg", "mixamorig:LeftLeg", "LowerLeg_L", "calf_l" } },
    { HumanBodyBones.LeftFoot, new[] { "LeftFoot", "J_Bip_L_Foot", "mixamorig:LeftFoot", "Foot_L", "foot_l" } },
    { HumanBodyBones.RightUpperLeg, new[] { "RightUpperLeg", "J_Bip_R_UpperLeg", "mixamorig:RightUpLeg", "UpperLeg_R", "thigh_r" } },
    { HumanBodyBones.RightLowerLeg, new[] { "RightLowerLeg", "J_Bip_R_LowerLeg", "mixamorig:RightLeg", "LowerLeg_R", "calf_r" } },
    { HumanBodyBones.RightFoot, new[] { "RightFoot", "J_Bip_R_Foot", "mixamorig:RightFoot", "Foot_R", "foot_r" } },
  };

  // 骨を探す：Humanoid 設定があればそれを使い、なければ名前で探す
  Transform Bone(HumanBodyBones id)
  {
    if (_animator != null && _animator.isHuman)
    {
      var t = _animator.GetBoneTransform(id);
      if (t != null) return t;
    }
    if (!BoneNames.TryGetValue(id, out var names)) return null;
    var all = _root.GetComponentsInChildren<Transform>(true);
    foreach (var n in names)
      foreach (var t in all)
        if (string.Equals(t.name, n, System.StringComparison.OrdinalIgnoreCase)) return t;
    return null;
  }

  // 体・首・腕・脚の形をした「見えない筒」を作る（服の内側を隠すため）
  void CreateBodyMask()
  {
    float torso = _modelTorso * bodyMaskSize;
    var neck = Bone(HumanBodyBones.Neck);
    var head = Bone(HumanBodyBones.Head);
    var chest = Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine) ?? _hips;
    if (neck != null) MakeMask(chest, _hips.position, neck.position, torso * 0.28f, torso * 0.19f);
    // 首：胸と首の間から頭の上まで（えりの内側・後ろを隠して、本人の首とあごを見せる）
    if (neck != null && head != null)
      MakeMask(neck, Vector3.Lerp(chest.position, neck.position, 0.55f), head.position + (head.position - neck.position) * 2.5f, torso * 0.14f, torso * 0.13f);
    MaskLimb(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, torso * 0.08f);
    MaskLimb(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, torso * 0.07f);
    MaskLimb(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, torso * 0.08f);
    MaskLimb(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, torso * 0.07f);
    MaskLimb(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, torso * 0.13f);
    MaskLimb(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, torso * 0.1f);
    MaskLimb(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, torso * 0.13f);
    MaskLimb(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, torso * 0.1f);
  }

  void MaskLimb(HumanBodyBones a, HumanBodyBones b, float radius)
  {
    var ta = Bone(a); var tb = Bone(b);
    if (ta == null || tb == null) return;
    // 服の袖・すそ・タイツの太さを測って、それより細い筒にする（ぴったりした服が消えないように）
    float garment = MeasureGarmentRadius(ta, ta.position, tb.position);
    if (garment <= 0f) return;            // この部分に服がない（半そでなど）
    float r = Mathf.Min(radius, garment * 0.6f);
    if (r < 0.002f) return;
    MakeMask(ta, ta.position, tb.position, r, r);
  }

  // 骨のまわりの服の頂点が、骨からどれくらい離れているか（細いほうから25%の値）
  float MeasureGarmentRadius(Transform bone, Vector3 a, Vector3 b)
  {
    var dists = new List<float>();
    foreach (var smr in _root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
    {
      var mesh = smr.sharedMesh;
      if (mesh == null || smr.bones == null) continue;
      int bi = System.Array.IndexOf(smr.bones, bone);
      if (bi < 0) continue;
      var weights = mesh.boneWeights;
      if (weights == null || weights.Length != mesh.vertexCount) continue;
      var baked = new Mesh();
      smr.BakeMesh(baked, true);
      var verts = baked.vertices;
      var m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
      var ab = b - a; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-8f);
      for (int i = 0; i < verts.Length && i < weights.Length; i++)
      {
        if (weights[i].boneIndex0 != bi || weights[i].weight0 < 0.5f) continue;
        var p = m.MultiplyPoint3x4(verts[i]);
        float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / len2);
        if (t <= 0.05f || t >= 0.95f) continue;
        dists.Add(Vector3.Distance(p, a + ab * t));
      }
      Destroy(baked);
    }
    if (dists.Count < 20) return -1f;
    dists.Sort();
    return dists[dists.Count / 4];
  }

  void MakeMask(Transform parent, Vector3 from, Vector3 to, float radiusX, float radiusZ)
  {
    var go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
    go.name = "BodyMask_" + parent.name;
    Destroy(go.GetComponent<Collider>());
    go.GetComponent<Renderer>().sharedMaterial = bodyMaskMaterial;
    go.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    var t = go.transform;
    var axis = to - from;
    t.position = (from + to) * 0.5f;
    var fwd = Vector3.ProjectOnPlane(_root.forward, axis.normalized);
    if (fwd.sqrMagnitude < 1e-6f) fwd = Vector3.ProjectOnPlane(_root.up, axis.normalized);
    t.rotation = Quaternion.LookRotation(fwd.normalized, axis.normalized);
    float r = Mathf.Max(radiusX, radiusZ);
    var world = new Vector3(radiusX * 2f, Mathf.Max(axis.magnitude * 0.5f + r, r), radiusZ * 2f);
    t.SetParent(parent, true);
    var ps = parent.lossyScale;
    t.localScale = new Vector3(world.x / ps.x, world.y / ps.y, world.z / ps.z);
  }

  void AddLimb(HumanBodyBones boneId, HumanBodyBones childId, int from, int to, HumanBodyBones shoulderId = HumanBodyBones.LastBone)
  {
    var bone = Bone(boneId);
    var child = Bone(childId);
    if (bone == null || child == null) return;
    var shoulder = shoulderId == HumanBodyBones.LastBone ? null : Bone(shoulderId);

    _limbs.Add(new Limb
    {
      bone = bone,
      restLocal = bone.localRotation,
      localDir = Quaternion.Inverse(bone.rotation) * (child.position - bone.position),
      from = from,
      to = to,
      shoulder = shoulder,
      shoulderRest = shoulder != null ? shoulder.localRotation : Quaternion.identity,
      shoulderRestPos = shoulder != null ? shoulder.localPosition : Vector3.zero,
    });
  }

  static void SetLayerRecursively(Transform t, int layer)
  {
    t.gameObject.layer = layer;
    foreach (Transform child in t) SetLayerRecursively(child, layer);
  }

  void UpdateRenderTexture()
  {
    var size = ((RectTransform)_view.transform).rect.size;
    int w = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(size.x)), 16, 4096);
    int h = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(size.y)), 16, 4096);
    if (_rt != null && _rt.width == w && _rt.height == h) return;

    if (_rt != null)
    {
      _cam.targetTexture = null;
      _rt.Release();
      Destroy(_rt);
    }
    _rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
    _cam.targetTexture = _rt;
    _cam.ResetAspect();
    if (_armCam != null) { _armCam.targetTexture = _rt; _armCam.ResetAspect(); }
    _view.texture = _rt;
  }

  void LateUpdate()
  {
    UpdateRenderTexture();

    bool hasPose;
    lock (_lock)
    {
      hasPose = _incomingHasPose;
      if (hasPose) System.Array.Copy(_incoming, _raw, LandmarkCount);
    }

    UpdateBackground();
    UpdateComposite();

    // 人が映っていないときは服を隠す
    _view.enabled = hasPose;
    if (!hasPose)
    {
      _hasSmoothed = false;
      UpdateHead(false);
      if (_faceMask != null) _faceMask.SetActive(false);
      foreach (var m in _realArmMasks) if (m != null) m.SetActive(false);
      return;
    }

    // 画像上の位置 → 画面の割合（0〜1）に変換して、なめらかにする
    float k = 1f - Mathf.Exp(-followSpeed * Time.deltaTime);
    float zSign = invertTurn ? -1f : 1f;
    var totalOffset = TotalOffset;
    for (int i = 0; i < LandmarkCount; i++)
    {
      var r = _raw[i];
      var p = new Vector3((mirror ? 1f - r.x : r.x) + totalOffset.x, 1f - r.y + totalOffset.y, r.z * zSign);
      _smoothed[i] = _hasSmoothed ? Vector3.Lerp(_smoothed[i], p, k) : p;
    }
    _hasSmoothed = true;
    UpdateHead(true);

    // 後ろ向きの判定（鼻が見えないとき）。行ったり来たりしないように幅を持たせる
    float noseVis = _raw[Nose].w;
    if (!detectBack) _isBack = false;
    else if (_isBack && noseVis > backThreshold + 0.3f) _isBack = false;
    else if (!_isBack && noseVis < backThreshold) _isBack = true;

    // 左右の対応：正面向きで肩がはっきり離れているときだけ決める
    // （正面向きのモデルは「左腕が画面の右側」に来るので、映像の向きに合わせる）
    float shoulderDx = _smoothed[LShoulder].x - _smoothed[RShoulder].x;
    if (!_swapDecided || (!_isBack && noseVis > 0.7f && Mathf.Abs(shoulderDx) > 0.08f))
    {
      _swapLR = shoulderDx < 0f;
      _swapDecided = true;
    }

    // 体の向き（左右の肩の奥行きの差から計算）
    _extraSwap = false;
    int ml = Map(LShoulder), mr = Map(RShoulder);
    float dx = _smoothed[ml].x - _smoothed[mr].x;
    float dz = _smoothed[ml].z - _smoothed[mr].z;
    float yaw = fitBodyTurn ? Mathf.Atan2(dz, dx) * Mathf.Rad2Deg : (dx >= 0f ? 0f : 180f);
    if (_isBack && Mathf.Abs(yaw) < 90f)
    {
      // 後ろ向きなのに MediaPipe が正面だと思っている場合：服を後ろ向きにして、左右の対応も入れ替える
      yaw = fitBodyTurn ? 180f + yaw : 180f;
      _extraSwap = true;
    }

    Vector3 shoulderC = (W(LShoulder) + W(RShoulder)) * 0.5f;
    Vector3 hipC = (W(LHip) + W(RHip)) * 0.5f;

    // 大きさ：肩〜腰の長さに合わせる
    float torso = Vector3.Distance(shoulderC, hipC);
    if (torso < 1e-5f) return;
    _root.localScale = Vector3.one * (_baseScale * torso / _modelTorso * TotalSize);

    // 回転：体の向き（縦軸まわり）＋体の傾き
    var camT = _cam.transform;
    Vector3 up = camT.InverseTransformDirection(shoulderC - hipC);
    float roll = Mathf.Atan2(-up.x, up.y) * Mathf.Rad2Deg;
    _root.rotation = Quaternion.AngleAxis(roll, camT.forward) * Quaternion.AngleAxis(-yaw, camT.up) * _baseRotation;

    UpdateFaceMask(camT);
    UpdateRealArmMasks(camT, torso);

    // 腕と脚：いったん基本姿勢に戻す
    foreach (var l in _limbs)
    {
      l.bone.localRotation = l.restLocal;
      if (l.shoulder != null) { l.shoulder.localRotation = l.shoulderRest; l.shoulder.localPosition = l.shoulderRestPos; }
    }

    // 位置：腰と肩の間の点を合わせる（肩寄りにすると、えりや肩のずれが減る）
    Vector3 modelShoulderC = Vector3.zero; int nsh = 0;
    foreach (var l in _limbs) if (l.shoulder != null) { modelShoulderC += l.bone.position; nsh++; }
    if (nsh > 0) modelShoulderC /= nsh; else modelShoulderC = _hips.position;
    float ab = nsh > 0 ? anchorToShoulders : 0f;
    _root.position += Vector3.Lerp(hipC, shoulderC, ab) - Vector3.Lerp(_hips.position, modelShoulderC, ab);


    // 腕と脚：関節の向きに合わせて回す
    float viewWorldWidth = 2f * _cam.orthographicSize * _cam.aspect;
    foreach (var l in _limbs)
    {
      int from = Map(l.from), to = Map(l.to);
      if (_raw[from].w < minVisibility || _raw[to].w < minVisibility) continue;

      Vector3 desired = W(to) - W(from);
      if (depthWeight > 0f)
      {
        // 奥行きは大きくぶれやすいので、画面上の長さの 0.75 倍までにおさえる
        float dzLimb = (_smoothed[to].z - _smoothed[from].z) * viewWorldWidth * depthWeight;
        float lim = desired.magnitude * 0.75f;
        desired += camT.forward * Mathf.Clamp(dzLimb, -lim, lim);
      }
      if (desired.sqrMagnitude < 1e-10f) continue;

      Vector3 current = l.bone.rotation * l.localDir;
      if (l.shoulder != null && shoulderShare > 0f)
      {
        // 回転の一部を肩に分ける（肩が少し上がる）
        var delta = Quaternion.FromToRotation(current, desired);
        l.shoulder.rotation = Quaternion.Slerp(Quaternion.identity, delta, shoulderShare) * l.shoulder.rotation;
        current = l.bone.rotation * l.localDir;
      }
      if (l.shoulder != null && shoulderSnap > 0f)
      {
        // 服の肩を本人の肩に引き寄せる（袖の付け根を本人の腕の付け根に合わせる）
        Vector3 diff = W(from) - l.bone.position;
        diff -= camT.forward * Vector3.Dot(diff, camT.forward);
        diff = Vector3.ClampMagnitude(diff, torso * 0.35f);
        l.shoulder.position += diff * shoulderSnap;
      }
      l.bone.rotation = Quaternion.FromToRotation(current, desired) * l.bone.rotation;
    }
  }

  // 左右を入れ替える場合の関節番号（11番以降は 奇数=左, 偶数=右）
  int Map(int i)
  {
    bool swap = _swapLR ^ _extraSwap;
    if (!swap || i < 11) return i;
    return (i % 2 == 1) ? i + 1 : i - 1;
  }

  Vector3 W(int i)
  {
    return _cam.ViewportToWorldPoint(new Vector3(_smoothed[i].x, _smoothed[i].y, Depth));
  }
}
