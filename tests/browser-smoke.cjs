const {chromium} = require("../.work/browser/node_modules/playwright");
const assert = require("node:assert/strict");
(async () => {
 const browser = await chromium.launch({channel:"chrome",headless:true});
 try {
 const a = await browser.newPage({viewport:{width:1366,height:820}});
 const b = await browser.newPage({viewport:{width:390,height:844},isMobile:true,hasTouch:true});
 const suffix = Date.now();
 const password = require("node:crypto").randomUUID();
 for (const [page,user] of [[a,"alice"],[b,"bob"]]) {
   page.setDefaultTimeout(10000);
   page.on("pageerror",e=>console.log("error",e.message.slice(0,120)));
   await page.goto("http://localhost:5241/");
   await page.waitForSelector("#health.on");

   await page.click("#toggle");
   await page.fill("#username",user+suffix);
   await page.fill("#email",user+suffix+"@example.test");
   await page.fill("#password",password);
   await page.click("#submit");
   await page.waitForSelector("#connection.on");
 }
 console.log("Two accounts ready");
 await a.locator("aside .new").click();
 await a.fill("#value","Design room");
 await a.click("#confirm");
 await a.click("#people");
 await a.fill("#value","bob"+suffix);
 await a.click("#confirm");
 await a.getByText("bob"+suffix,{exact:true}).waitFor();
 await a.click("#close");
 await b.click("#refresh");
 await b.click("#rooms button");
 await b.waitForSelector("#feed>p");
 const send=async (page,text)=>{await page.fill("#text",text);await page.click("#send")};
 await send(a,"Did the updated sketches come through?");
 await b.locator("article").first().waitFor();
 await send(b,"Yes, just got them!");
 await a.locator("article").nth(1).waitFor();


 console.log("Two-way messaging works");
 await b.context().setOffline(true);
 await b.waitForSelector("#connection:not(.on)",{state:"attached",timeout:45000});
 await send(a,"Offline <script> check");
 await a.locator("article").nth(2).waitFor();
 await b.context().setOffline(false);
 await b.locator("article").nth(2).waitFor({timeout:20000});
 assert.deepEqual(await b.locator("article p").allTextContents(),await a.locator("article p").allTextContents());
 await b.reload();
 await b.click("#rooms button");
 await b.locator("article").nth(2).waitFor();
 console.log("Offline catch-up, text escaping and reload passed");
 await a.click("#people");
 a.on("dialog", d=>d.accept());
 await a.click(".danger");
 await a.waitForSelector(".danger",{state:"detached"});
 await send(b,"should be rejected");
 await b.getByText(/no longer have access/i).waitFor();
 await b.click("#back");
 await b.click("#logout");
 await b.waitForSelector("#welcome");
 await b.fill("#username","bob"+suffix);
 await b.fill("#password",password);
 await b.click("#submit");
 await b.waitForSelector("#connection.on");
 assert.equal(await b.locator("#rooms button").count(),0);
 console.log("Eviction, sign-out, and login passed");
 } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exitCode=1});
