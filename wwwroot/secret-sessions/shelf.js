import { clean } from './design.js';
import { surface } from './art.js';

export function memory(key) {
    return {
        load() {
            try { return clean(JSON.parse(localStorage.getItem(key+'.draft'))); }
            catch { return clean(); }
        },
        save(draft) {
            try { localStorage.setItem(key+'.draft',JSON.stringify(draft)); return true; }
            catch { return false; }
        }
    };
}

// Only replace our local list after a successful, revision-checked write.
export class Shelf {
    constructor(url,playerRoot) {
        this.url=url;
        this.token=playerRoot.querySelector('input[name="__RequestVerificationToken"]')?.value;
        this.records=[];
        this.loaded=false;
        this.busy=false;
    }
    async run(records) {
        if (this.busy) throw Error('A shelf update is still in progress.');
        if (records && !this.loaded) throw Error('Reload your shelf before saving.');
        const options={cache:'no-store',redirect:'manual',credentials:'same-origin'};
        if (records) {
            if (records.length>24) throw Error('Shelf full. Remove a record first (24 maximum).');
            if (JSON.stringify(records).length>4000000) throw Error('Shelf full. Remove a photo or record.');
            options.method='POST';
            options.headers={'Content-Type':'application/json',RequestVerificationToken:this.token};
            options.body=JSON.stringify({ revision:this.revision, records });
        }
        this.busy=true;
        try {
            const response=await fetch(this.url,options);
            if (response.status===409) {
                this.loaded=false;
                throw Error('Another tab changed the shelf. Reload the shelf and review your draft.');
            }
            if (window.itCheckSessionExpired?.(response) || !response.ok)
                throw Error('Account shelf unavailable. Your draft stays here. Retry in Shelf.');
            const result=await response.json();
            if (!result.revision) throw Error('Unexpected shelf response.');
            this.records=records || result.records.map(item=>{
                if (item.v!==1 || typeof item.id!=='string') throw Error('Unsupported record version.');
                return {...clean(item),v:1,id:item.id};
            });
            this.loaded=true;
            this.revision=result.revision;
        } finally { this.busy=false; }
    }
}

export async function upload(file) {
    if (!file || !['image/png','image/jpeg','image/webp'].includes(file.type) || file.size>6000000)
        throw Error('Choose a PNG, JPEG or WebP up to 6 MB.');
    const bitmap=await createImageBitmap(file);
    try {
        if (bitmap.width*bitmap.height>24000000) throw Error('Choose a photo under 24 megapixels.');
        const scale=Math.min(1,900/Math.max(bitmap.width,bitmap.height));
        const canvas=surface(Math.max(1,Math.round(bitmap.width*scale)),Math.max(1,Math.round(bitmap.height*scale)));
        canvas.getContext('2d').drawImage(bitmap,0,0,canvas.width,canvas.height);
        for(const quality of [.87,.71,.53,.34]) {
            const data=canvas.toDataURL('image/jpeg',quality);
            if(data.length<=330000) return data;
        }
        throw Error('Use a smaller photo.');
    } finally { bitmap.close(); }
}

export function readImage(src) {
    const image=new Image();
    image.src=src;
    return image.decode().then(()=>image);
}

export function download(canvas,name) {
    canvas.toBlob(blob=>{
        if(!blob) return;
        const link=document.createElement('a');
        link.href=URL.createObjectURL(blob);
        link.download='iskolartunes-'+name+'.png';
        link.click();
        setTimeout(()=>URL.revokeObjectURL(link.href),5000);
    });
}
