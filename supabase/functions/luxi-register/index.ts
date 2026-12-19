// This public signup endpoint accepts only a username and an account password.
// The server chooses the identifier, confirmation flag and all other user fields.
const headers = {
  "Access-Control-Allow-Origin": "*",
  "Access-Control-Allow-Headers": "apikey, content-type",
  "Access-Control-Allow-Methods": "POST, OPTIONS",
  "Cache-Control": "no-store"
};
const reply = (status:number) => new Response(null, { status, headers });
// Fast rejection before database work. The global SQL signup budget remains authoritative.
const bursts=new Map<string,{count:number,until:number}>();
function permit(bucket:string, limit:number) {
  const now=Date.now();
  const previous=bursts.get(bucket);
  if(previous && previous.until>now) return ++previous.count<=limit;
  if(bursts.size>=2048) {
    for(const [name,item] of bursts) if(item.until<=now) bursts.delete(name);
    if(bursts.size>=2048) return false;
  }
  bursts.set(bucket,{count:1,until:now+60000});
  return true;
}
Deno.serve(async req => {
  if (req.method === "OPTIONS") return reply(204);
  if (req.method !== "POST") return reply(405);
  const ip=(req.headers.get("x-forwarded-for")||"unknown").split(",")[0].trim().slice(0,64);
  if(!permit("all",120) || !permit("ip:"+ip,12)) return reply(429);
  const keys = Object.values(JSON.parse(Deno.env.get("SUPABASE_PUBLISHABLE_KEYS") || "{}"));
  if (!req.headers.get("apikey") || !keys.includes(req.headers.get("apikey"))) return reply(401);
  if (Number(req.headers.get("content-length") || 0) > 2048) return reply(413);
  try {
    const reader=req.body?.getReader();
    if(!reader)return reply(400);
    const body=new Uint8Array(2048);
    let length=0;
    while(true) {
      const {done,value}=await reader.read();
      if(done)break;
      if(length+value.length>body.length){await reader.cancel();return reply(413);}
      body.set(value,length);
      length+=value.length;
    }
    const {handle,password} = JSON.parse(new TextDecoder().decode(body.subarray(0,length)));
    if (typeof handle !== "string" || !/^[a-z0-9_]{4,30}$/.test(handle) ||
        typeof password !== "string" || password.length < 12 || new TextEncoder().encode(password).length > 72)
      return reply(400);
    if(!permit("id:"+handle,4))return reply(429);
    const url = Deno.env.get("SUPABASE_URL")!;
    const key = Deno.env.get("SUPABASE_SERVICE_ROLE_KEY")!;
    const post = (path:string, value:unknown) => fetch(url+path, {
      method:"POST", headers:{"Content-Type":"application/json",apikey:key,Authorization:"Bearer "+key},
      body:JSON.stringify(value)
    });
    const budget = await post("/rest/v1/rpc/luxi_signup_slot",{});
    if (!budget.ok) return reply(503);
    if (await budget.json() !== true) return reply(429);
    const created = await post("/auth/v1/admin/users",{
      email:handle+"@accounts.luxi.invalid",password,email_confirm:true
    });
    await created.body?.cancel();
    return reply(created.ok ? 201 : created.status === 422 ? 409 : 400);
  } catch { return reply(400); }
});
