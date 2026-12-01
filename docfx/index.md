---
_layout: landing
---

<div class="rc-hero">
<div class="rc-hero-text">
<h1>Barcodes and QR&nbsp;codes for .NET</h1>
<ul class="rc-facts">
<li><strong>No dependencies.</strong> 15 symbologies and 7 output formats, all drawn in pure&nbsp;C#.</li>
<li><strong>Measured speed.</strong> 2–3× faster than QRCoder and 100× faster than BarcodeLib.</li>
<li><strong>Pix and boleto built in.</strong> Checked against real boletos and banking apps.</li>
</ul>

```bash
dotnet add package RC3PO.Barcode
```

```csharp
string svg = BarcodeBuilder
    .Create("590123412345",
            BarcodeType.Ean13)
    .ToSvg();
```

</div>
<figure class="rc-label"><img src="../tests/RC3PO.Barcode.Tests/Golden/ean13.svg" width="468" alt="EAN-13 barcode for 5901234123457, rendered by RC3PO.Barcode"><figcaption><code>590123412345</code>, check digit 7 added</figcaption></figure>
</div>

<section class="rc-formats" aria-labelledby="formats">
<h2 id="formats">The same EAN-13, every way the library writes it</h2>
<p>These are the golden files the test suite compares every build against. One layout feeds every renderer, so bars and text land in the same place in each format. Open any of them.</p>
<ul class="rc-rail">
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.svg"><span class="rc-art"><img src="../tests/RC3PO.Barcode.Tests/Golden/ean13.svg" alt=""></span><span class="rc-cap"><code>ToSvg()</code><span>Vector, one path</span></span></a></li>
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.png"><span class="rc-art"><img class="rc-px" src="../tests/RC3PO.Barcode.Tests/Golden/ean13.png" alt=""></span><span class="rc-cap"><code>ToPng()</code><span>1-bit PNG</span></span></a></li>
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.bmp"><span class="rc-art"><img class="rc-px" src="../tests/RC3PO.Barcode.Tests/Golden/ean13.bmp" alt=""></span><span class="rc-cap"><code>ToBmp()</code><span>1-bit BMP</span></span></a></li>
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.pdf"><span class="rc-art"><span class="rc-page"><img src="../tests/RC3PO.Barcode.Tests/Golden/ean13.svg" alt=""></span></span><span class="rc-cap"><code>ToPdf()</code><span>PDF 1.4 page</span></span></a></li>
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.eps"><span class="rc-art"><pre>%!PS-Adobe-3.0 EPSF-3.0
%%BoundingBox: 0 0 234 120
%%HiResBoundingBox: 0 0 234 120
%%Creator: RC3PO.Barcode
%%LanguageLevel: 2
%%Pages: 1
%%EndComments
1 1 1 setrgbcolor
0 0 234 120 rectfill
0 0 0 setrgbcolor
22 9 2 111 rectfill
26 9 2 111 rectfill</pre></span><span class="rc-cap"><code>ToEps()</code><span>EPSF-3.0</span></span></a></li>
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.zpl"><span class="rc-art"><pre>^XA
^PW234
^LL120
^FO22,0^GB2,111,2^FS
^FO26,0^GB2,111,2^FS
^FO34,0^GB2,100,2^FS
^FO38,0^GB4,100,4^FS
^FO44,0^GB2,100,2^FS
^FO50,0^GB6,100,6^FS
^FO58,0^GB4,100,4^FS
^FO66,0^GB4,100,4^FS
^FO74,0^GB2,100,2^FS</pre></span><span class="rc-cap"><code>ToZpl()</code><span>Zebra ZPL</span></span></a></li>
<li><a class="rc-format" href="../tests/RC3PO.Barcode.Tests/Golden/ean13.txt"><span class="rc-art"><pre class="rc-ascii">       █ █   █ ██ █  ███ ██  ██  █  ██ ████ 
       █ █   █ ██ █  ███ ██  ██  █  ██ ████ 
       █ █   █ ██ █  ███ ██  ██  █  ██ ████ 
       █ █   █ ██ █  ███ ██  ██  █  ██ ████ 
       █ █   █ ██ █  ███ ██  ██  █  ██ ████ 
  5                         901234          </pre></span><span class="rc-cap"><code>ToAscii()</code><span>Terminal</span></span></a></li>
</ul>
</section>

<section class="rc-index" aria-label="Documentation">
<div><h2>Learn</h2><ul><li><a href="../README.md#install">Install</a><span>The three packages and what each adds</span></li><li><a href="../README.md#symbologies">Symbologies</a><span>All 15, with the content each accepts</span></li><li><a href="../README.md#options">Options</a><span>Size, rotation, colors, fonts, logos, bytes</span></li><li><a href="../docs/USE-CASES.md">Use cases</a><span>Which symbology and output for each job</span></li></ul></div>
<div><h2>Reference</h2><ul><li><a href="api/RC3PO.Barcode.Core.BarcodeBuilder.yml">BarcodeBuilder</a><span>Create, configure, render</span></li><li><a href="api/index.md">API overview</a><span>Where to start in the reference</span></li><li><a href="api/RC3PO.Barcode.Payloads.yml">Payloads</a><span>Pix, boleto, Wi-Fi, vCard</span></li><li><a href="api/RC3PO.Barcode.Renderers.yml">Renderers</a><span>The seven built-in outputs</span></li></ul></div>
<div><h2>Project</h2><ul><li><a href="../docs/BENCHMARKS.md">Benchmarks</a><span>Every scenario, method and fairness rules</span></li><li><a href="../CHANGELOG.md">Changelog</a><span>What changed in each version</span></li><li><a href="../docs/TEST-PLAN.md">Test plan</a><span>What the tests prove, and what they cannot</span></li><li><a href="demo/index.md">Live demo</a><span>Every option in the browser, nothing sent to a server</span></li></ul></div>
</section>
