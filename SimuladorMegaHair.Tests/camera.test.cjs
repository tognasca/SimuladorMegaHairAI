const {test}=require("node:test");
const assert=require("node:assert/strict");
const vm=require("node:vm");
const fs=require("node:fs");
const path=require("node:path");
const root=path.join(__dirname,"../SimuladorMegaHair.Web");
const code=fs.readFileSync(path.join(root,"wwwroot/js/espelho.js"),"utf8");
function carregar(){
    const desenhos=[];
    const ctx={drawImage:(_, ...args)=>desenhos.push(args)};
    const document={addEventListener(){},createElement(){
        return {getContext:()=>ctx,toBlob:fn=>fn(new Blob(["foto"]))};
    }};
    const window={};
    vm.runInNewContext(code,{window,document,URL,Blob,console,cancelAnimationFrame(){}});
    return {camera:window.megaHairEspelho,desenhos,ctx};
}
for(const [w,h] of [[1920,1080],[1280,720],[640,480],[1080,1920],[1440,1920],[4032,3024],[720,720]]){
  for(const zoom of [1,1.2,1.5]){
    test(w+"x"+h+" · "+zoom+"x · enquadramento idêntico",async()=>{
        const {camera,desenhos,ctx}=carregar();
        camera._video={videoWidth:w,videoHeight:h,readyState:4};
        camera.definirZoom(zoom);
        camera._desenharQuadro(camera._video,ctx,{width:576,height:768},"natural",0);
        const foto=await camera.capturar();
        assert(foto.ok);
        const [previa,salva]=desenhos;
        assert.deepEqual(previa.slice(0,4),salva.slice(0,4));
        const [x,y,rw,rh]=salva;
        assert(Math.abs(rw/rh-.75)<1e-8);
        assert(Math.abs((rw+2*x)-w)<1e-7);
        assert(Math.abs((rh+2*y)-h)<1e-7);
        assert(Math.abs(rh*zoom-Math.min(h,w/.75))<1e-6);
        assert(Math.abs(foto.largura-foto.altura*.75)<1);
        assert(foto.altura<=1536);
        if(w===1920 && h===1080 && zoom===1) assert.deepEqual(salva.slice(0,4),[555,0,810,1080]);
        URL.revokeObjectURL(foto.urlNatural);
    });
  }
}
test("Guia e moldura 3:4 sem zoom mínimo obrigatório",()=>{
    const pagina=fs.readFileSync(path.join(root,"Components/Pages/Captura.razor"),"utf8");
    const css=fs.readFileSync(path.join(root,"wwwroot/css/espelho-camera.css"),"utf8");
    assert.match(pagina,/class="mh-guia" viewBox="0 0 300 400"/);
    assert.match(css,/\.mh-espelho-meio \.mh-palco\s*\{[^}]*aspect-ratio: 3 \/ 4/);
    assert(!code.includes("zoom:cap.zoom.min"));
});
