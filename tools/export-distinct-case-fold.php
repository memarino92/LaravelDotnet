<?php

namespace LaravelDotnetReference;

require __DIR__.'/reference-validation/replay.php';
if (PHP_VERSION!=='8.4.29' || PCRE_VERSION!=='10.44 2024-06-07') throw new \RuntimeException('Use the pinned PHP/PCRE reference runtime.');
class DistinctFoldProbe extends RecordingValidator
{
    public function folded(string $value): string {
        [$groups]=$this->getCaseInsensitiveDistinctValueGroups($value);
        $key=array_key_first($groups);
        if (!str_starts_with($key,'folded:')) throw new \RuntimeException('Unexpected case group.');
        return substr($key,7);
    }
}
$probe=(new \ReflectionClass(DistinctFoldProbe::class))->newInstanceWithoutConstructor();
$parents=[];$edges=[];$count=0;
$find=function(int $code)use(&$find,&$parents):int { return isset($parents[$code]) ? $parents[$code]=$find($parents[$code]) : $code; };
for ($code=0;$code<=0x10ffff;$code++) {
    if ($code>=0xd800 && $code<=0xdfff) continue;
    $count++;$text=mb_chr($code,'UTF-8');$folded=$probe->folded($text);
    if (mb_strlen($folded,'UTF-8')!==1) throw new \RuntimeException('Simple folding expanded a scalar.');
    $other=mb_ord($folded,'UTF-8');
    if ($other===$code || preg_match('/\A'.preg_quote($text,'/').'\z/iu',$folded)!==1) continue;
    $edges[]=[$code,$other];$a=$find($code);$b=$find($other);if($a!==$b)$parents[max($a,$b)]=min($a,$b);
}
$mappings=[];$digest=hash_init('sha256');
for ($code=0;$code<=0x10ffff;$code++) {
    if ($code>=0xd800 && $code<=0xdfff) continue;
    $folded=$find($code);if($folded!==$code)$mappings[]=[$code,$folded];hash_update($digest,pack('V',$folded));
}
$probes=[];$translator=new \Illuminate\Translation\Translator(new \Illuminate\Translation\ArrayLoader,'en');
foreach ([['A','a'],['K','K'],['S','ſ'],['ß','ẞ'],['ss','ß'],['I','ı'],['I','İ'],['Σ','ς'],["\u{A7DA}","\u{A7DB}"],["\u{1FD3}","\u{0390}"],["\u{10D50}","\u{10D70}"],['𐐀','𐐨'],["a","A\n"],["a\n","A"],["a","A\n\n"],["a","A\r\n"],['a.b','A.B'],['a/b','A/B'],['a+$','A+$'],['é','é'],['',''],['01','1'],['1',1],['a',true]] as $values) {
    $v=new RecordingValidator($translator,['items'=>$values],['items.*'=>'distinct:ignore_case']);
    $probes[]=['values'=>$values,'errors'=>array_keys($v->messages()->getMessages())];
}
file_put_contents($argv[2],json_encode(['php'=>PHP_VERSION,'pcre'=>PCRE_VERSION,'scalarCount'=>$count,'sha256'=>hash_final($digest),'edges'=>$edges,'mappings'=>$mappings,'probes'=>$probes],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
