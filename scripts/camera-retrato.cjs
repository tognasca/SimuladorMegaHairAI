const {chromium}=require("playwright");
const assert=require("node:assert/strict");
(async()=>{
 const browser=await chromium.launch({channel:"msedge",headless:true});
 const base=process.env.CAMERA_TEST_URL || "http://127.0.0.1:55187";
 try {
 for(const [width,height,w,h,zoom] of [[390,844,1920,1080,1],[360,740,1080,1920,1.2],[768,1024,1440,1920,1.5],[844,390,1280,720,1],[640,360,1280,720,1.5]]){
 const p=await browser.newPage({viewport:{width,height},isMobile:true,hasTouch:true,serviceWorkers:"block"});
 p.setDefaultTimeout(45000);
 const errors=[];
 p.on("pageerror",e=>errors.push(e.message));
 await p.route("**/*",route=>route.request().url().startsWith(base+"/")?route.continue():route.abort());
 await p.addInitScript(({w,h})=>{
   Object.defineProperty(navigator.mediaDevices,"getUserMedia",{value:async ()=>{
     const src=document.createElement("canvas");src.width=w;src.height=h;
     const ctx=src.getContext("2d");
     function paint(){
       ctx.fillStyle="#26ac71";ctx.fillRect(0,0,w,h);
       ctx.fillStyle="#f43024";ctx.fillRect(w*.45,h*.45,w*.1,h*.1);
     }
     paint();window.testSource=src;setInterval(paint,150);
     return src.captureStream(10);
   }});
 },{w,h});
 await p.goto(base+"/captura",{waitUntil:"domcontentloaded"});
 await p.getByRole("button",{name:"Tirar selfie"}).click();
 await p.waitForFunction(()=>document.querySelector(".mh-obturador:enabled") && window.megaHairEspelho?._video?.readyState>=2);
 await p.locator(".mh-zoom button").nth([1,1.2,1.5].indexOf(zoom)).click();
 await p.waitForFunction(z=>window.megaHairEspelho._zoom===z,zoom);
 await p.waitForFunction(()=>document.querySelector("#mh-preview").getContext("2d").getImageData(12,12,1,1).data[1]>120);
 const box=await p.evaluate(()=>{
   const rect=s=>document.querySelector(s).getBoundingClientRect().toJSON();
   return {preview:rect("#mh-preview"),guide:rect(".mh-guia"),shoot:rect(".mh-obturador"),zoom:rect(".mh-zoom")};
 });
 const {preview,guide,shoot}=box;
 console.log(width,height,"área",preview.width,preview.height,"obturador",shoot.bottom);
 for(const k of ["x","y","width","height"]) assert(Math.abs(preview[k]-guide[k])<1,k);
 assert(Math.abs(preview.width/preview.height-.75)<.012);
 assert(box.zoom.left>=preview.left && box.zoom.right<=preview.right); assert(shoot.bottom<=height+1 && preview.top>=-1 && box.zoom.bottom<=height+1);
 await p.getByRole("button",{name:"Tirar foto",exact:true}).click();
 const img=p.locator('img[alt="Sua foto"]').first();
 await img.waitFor();
 const result=await img.evaluate(async el=>{
   await el.decode();
   const c=document.createElement("canvas");c.width=90;c.height=120;
   const ctx=c.getContext("2d");ctx.drawImage(el,0,0,90,120);
   return [el.naturalWidth,el.naturalHeight,ctx.getImageData(10,10,1,1).data[1],ctx.getImageData(45,60,1,1).data[0]];
 });
 console.log("imagem",result);
 assert(Math.abs(result[0]/result[1]-.75)<.003 && result[2]>120 && result[3]>180);
 assert.deepEqual(errors,[]);
 await p.close();
 }
 } finally {await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
