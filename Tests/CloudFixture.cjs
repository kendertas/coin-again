// Isolated test-process transport. There are no outbound network requests.
globalThis.fetch=async (url,options)=>{
    const target=String(url);
    if(target==="https://api.openai.com/v1/models")
        return Response.json({models:[{slug:"fixture-model",display_name:"Fixture",visibility:"list"}]});
    if(target!=="https://api.openai.com/v1/responses")throw Error("Unexpected route");
    const payload=JSON.parse(options.body);
    if(payload.store!==false || !payload.stream || payload.model!=="fixture-model" ||
        !payload.input[0].content.includes("fixture focus") || !payload.instructions.includes("MIXED"))throw Error("Invalid input");
    const events=[{type:"response.output_text.delta",delta:"DOWN"},{type:"response.completed",response:{id:"test"}}];
    return new Response(events.map(e=>"event: "+e.type+"\ndata: "+JSON.stringify(e)+"\n\n").join(""),{headers:{"Content-Type":"text/event-stream"}});
};

