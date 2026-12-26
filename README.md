# AiCad Beam Agent — وكيل الكمرات داخل أوتوكاد

أداة مفتوحة المصدر (MIT) تقرا **جدول الكمرات العربي** اللي مرسوم جوه لوحة الـDWG، تحوّله لبيانات،
وتطلع **شوب دروينج** فيه قطاع لكل كمرة + جدول تسليح عربي + أطوال قص وأشكال الأسياخ + الأوزان.
مجانية، أوفلاين، بدون أي اشتراك أو API مدفوع، وبدون ما تلمس اللوحة الأصلية.

## اللي بيشتغل فعلاً في النسخة 0.1

1. **قراءة الجدول من الرسم** — نصوص TEXT / MTEXT / TABLE / خصائص البلوكات، في الموديل سبيس أو اللياوت،
   جوه بلوك أو برّه. الأعمدة تتعرّف من كلمات العنوان العربي (كمرة، عرض، عمق، علوي، سفلي، كانات، بحر/طول، عدد).
2. **سؤال العُرف مرة واحدة لكل ملف** — المقاسات من الجدول ولا من البلان؟ التسليح من الجدول ولا محسوب؟
   الوحدة؟ البحر الافتراضي؟ النص العربي منطقي ولا معكوس؟ الإجابات تتحفظ في ملف جانب الرسم:
   `اسم-الملف.dwg.aicad.json` وبتتقرأ تلقائيًا في كل مرة بعد كده.
3. **جدول تسليح (BBS)** — طول القص = البحر + 2×(معامل التثبيت × القطر)، الكانة = محيط القطاع الصافي + خطافين،
   عدد الكانات من البحر والمسافة، الوزن = d²/162 كجم/م.
4. **شوب دروينج DXF** — قطاعات بمقياس حقيقي مع الأسياخ والكانات، جدول كمرات عربي، وجدول BBS، بترتيب أعمدة من اليمين لليسار.
5. **أوامر أوتوكاد**: `AICADBEAM` (يقرا ويرسم)، `AICADBEAMSETUP` (يعيد الأسئلة)، `AICADBEAMCHECK` (تقرير بدون رسم).

![نموذج شوب دروينج مولّد من الأداة](docs/shop-drawing-sample.png)

## القياس والبنود (مكتبة خارجية)
القياس الهندسي (أطوال، مساحات، بلوكات) وتحويله لبنود مسعّرة بيفوض لمكتبة **dxf-takeoff** (MIT، نسخة مثبّتة) — التفاصيل والترخيص في `vendor/README.md`.
بنشغّلها من `tools/takeoff_guarded.py` اللي بيتحقق من وحدة الرسم الأول من الأبعاد المرسومة نفسها بدل ما يثق في `$INSUNITS`:
```
python3 tools/dxf_units.py لوحة.dxf
python3 tools/takeoff_guarded.py لوحة.dxf --out-units m --rules takeoff.toml --xlsx boq.xlsx
```

## التشغيل

### 1) النسخة اللي بتشتغل من غير أوتوكاد (قلب الحساب)
```
dotnet build src/AiCad.Cli/AiCad.Cli.csproj
python3 tools/dxf_probe.py لوحة.dxf entities.json      # أو: dwg2dxf لوحة.dwg && dxf_probe
dotnet src/AiCad.Cli/bin/Debug/net8.0/aicad.dll analyze --entities entities.json --settings s.json --out r.json
python3 tools/render_shop.py r.json out/shop           # يطلع shop.dxf + shop.png
```

### 2) النسخة اللي جوه أوتوكاد (2021 وأحدث)
```
dotnet build src/AiCad.AutoCad/AiCad.AutoCad.csproj -c Release -p:AcCadDir="C:\Program Files\Autodesk\AutoCAD 2024\"
```
بعدها `NETLOAD` على `AiCad.AutoCad.dll` واكتب `AICADBEAM`.
نسخة 2021–2024 بتتبني على net48، ونسخة 2025–2026 على net8.0-windows.

## المتطلبات
- ويندوز + أوتوكاد 2021 أو أحدث.
- .NET SDK 8 لبناء الأدوات (مش مطلوب وقت التشغيل جوه أوتوكاد لو بنيت net48).
- بايثون 3 + ezdxf + matplotlib (اختياري، بس لأدوات الاختبار والمعاينة).

## الحالة (اقرا ده قبل ما تعتمد على الأرقام)
| الحاجة | متحققة بإيه |
|---|---|
| قراءة الجدول العربي (منطقي ومعكوس) | 55 اختبار آلي + لوحتين عيّنة DXF |
| حساب أطوال القص والأوزان | اختبارات حسابية بالأرقام اليدوية |
| حفظ إعدادات كل ملف | اختبار round-trip + تشغيل CLI مرتين |
| رسم الشوب دروينج | DXF + صورة PNG اتراجعت بصريًا |
| الطبقة اللي جوه أوتوكاد | كود مبني على .NET API، **لسه ما اشتغلتش جوه أوتوكاد** |

العيّنات اصطناعية (مبنية بـezdxf) لحد ما توصل لوحة DWG حقيقية من شغل مكتبي.

## خطة المرحلة الثانية
- قراءة أبعاد الكمرات من البلان بالـtags بدل الجدول.
- حساب التسليح من الأحمال (مش من الجدول).
- أشكال أسياخ إضافية (سيخ منحني، أشكال U) ولوحة تجميع.
- اختبار على لوحات R14/2000/2018 حقيقية عبر LibreDWG + جوّه أوتوكاد 2024/2026.

## الترخيص
MIT — شوف `LICENSE`. الأداة بتستخدم بس مكتبات مفتوحة (ezdxf في أدوات الاختبار).

---

# AiCad Beam Agent (English)

An MIT-licensed, offline AutoCAD add-in that reads the **Arabic beam schedule drawn inside a DWG**
and produces a shop drawing: one 2D section per beam with its bars and stirrups, an Arabic
reinforcement table, bar cut lengths and shapes, and steel weights. No subscription, no cloud
service, no paid API. AutoCAD 2021 or newer, Windows.

## What works in v0.1

1. **Reads the schedule from the drawing** — TEXT / MTEXT / TABLE cells and block attributes, in
   model space or any layout, inside blocks or not. Columns are recognised from Arabic header
   keywords (كمرة، عرض، عمق، علوي، سفلي، كانات، بحر/طول، عدد) and mapped by position.
2. **Asks the drawing convention once per file** — dimensions from the schedule or from the plan
   tags? reinforcement from the schedule or computed? units? default span? Arabic text logical or
   reversed? The answers are stored in a sidecar next to the drawing (`<name>.dwg.aicad.json`) and
   reused automatically on every later run.
3. **Bar bending schedule** — cut length = span + 2×(anchorage factor × diameter); stirrup =
   clear perimeter + two hooks; stirrup count from span and spacing; weight = d²/162 kg/m.
4. **Shop drawing (DXF)** — true-size sections with bars and stirrups, Arabic beam table and BBS
   table laid out right-to-left.
5. **AutoCAD commands** — `AICADBEAM` (read and draw), `AICADBEAMSETUP` (re-answer the convention),
   `AICADBEAMCHECK` (report only). One UNDO reverts the generated drawing.

## Measurement and BOQ (third-party)
Geometric measurement (lengths, areas, block counts) and the priced BOQ come from **dxf-takeoff**
(MIT, pinned version) — see `vendor/README.md` for the attribution and the exact commit.
We run it through `tools/takeoff_guarded.py`, which verifies the drawing unit from the drawing's
own dimensions before trusting `$INSUNITS`:
```
python3 tools/dxf_units.py drawing.dxf
python3 tools/takeoff_guarded.py drawing.dxf --out-units m --rules takeoff.toml --xlsx boq.xlsx
```

## Build and run

Head-less (all the parsing and the maths, no AutoCAD needed):
```
dotnet build src/AiCad.Cli/AiCad.Cli.csproj
python3 tools/dxf_probe.py drawing.dxf entities.json
dotnet src/AiCad.Cli/bin/Debug/net8.0/aicad.dll analyze --entities entities.json --settings s.json --out r.json
python3 tools/render_shop.py r.json out/shop
```

Inside AutoCAD:
```
dotnet build src/AiCad.AutoCad/AiCad.AutoCad.csproj -c Release -p:AcCadDir="C:\Program Files\Autodesk\AutoCAD 2024\"
```
Then `NETLOAD` the built `AiCad.AutoCad.dll` and run `AICADBEAM`.
AutoCAD 2021–2024 use the net48 build; AutoCAD 2025–2026 use the net8.0-windows build.

## Status (read before trusting the numbers)

| Area | Verified by |
|---|---|
| Arabic schedule reading (logical and reversed text) | 55 automated tests + two sample DXFs |
| Cut lengths, stirrup shape, weights | hand-computed unit tests |
| Per-file settings persistence | round-trip test + two CLI runs |
| Shop drawing output | DXF + PNG inspected visually |
| The AutoCAD layer itself | written against the .NET API, **not yet run inside AutoCAD** |

The sample drawings are synthetic (built with ezdxf) until a real office DWG is available.

## Roadmap
- Dimensions from plan beam tags instead of the schedule.
- Reinforcement computed from loads.
- More bar shapes (bent-up, U) and a bar mark assembly sheet.
- Test on real R14/2000/2018 drawings through LibreDWG, and inside AutoCAD 2024/2026.

## License
MIT — see `LICENSE`.
