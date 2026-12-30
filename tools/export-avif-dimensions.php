<?php

namespace LaravelDotnetReference;

use Illuminate\Translation\ArrayLoader;
use Illuminate\Translation\Translator;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
if (PHP_VERSION !== '8.4.29') throw new \RuntimeException('AVIF observations require the pinned PHP 8.4.29 runtime.');

function avifBox(string $type, string $content, int $mode = 0): string {
    return ($mode === 1 ? pack('Na4NN',1,$type,0,strlen($content)+16) : pack('Na4',$mode === 2 ? 0 : strlen($content)+8,$type)).$content;
}
function avifFull(string $type, string $content, int $version = 0, int $flags = 0, int $mode = 0): string {
    return avifBox($type,chr($version).substr(pack('N',$flags),1).$content,$mode);
}
function avifSize(int $width = 31, int $height = 17, int $version = 0): string {
    return avifFull('ispe',pack('NN',$width,$height),$version);
}
function avifCodec(int $flags = 0): string { return avifBox('av1C',"\x81\0".chr($flags)); }
function avifProperties(array $properties, array $links, int $version = 0, int $flags = 0): string {
    $body = pack('N',count($links));
    foreach ($links as [$id,$indices]) {
        $body .= pack($version === 0 ? 'nC':'NC',$id,count($indices));
        foreach ($indices as $index) $body .= pack(($flags&1) ? 'n':'C',$index);
    }
    return avifBox('iprp',avifBox('ipco',implode('',$properties)).avifFull('ipma',$body,$version,$flags));
}
function avifReferences(array $links, int $version = 0): string {
    $body = '';
    foreach ($links as [$parent,$children]) {
        $references = pack('nn',$parent,count($children));
        foreach ($children as $child) $references .= pack('n',$child);
        $body .= avifBox('dimg',$references);
    }
    return avifFull('iref',$body,$version);
}
function avifImage(array $options = []): string {
    $primary = $options['primary'] ?? 1;
    $primaryVersion = $options['primaryVersion'] ?? 0;
    $pieces = [
        'pitm'=>avifFull('pitm',pack($primaryVersion === 0 ? 'n':'N',$primary),$primaryVersion),
        'iinf'=>$options['info'] ?? avifFull('iinf',pack('n',0)),
        'iprp'=>avifProperties($options['properties'] ?? [avifSize(),avifCodec()],$options['links'] ?? [[$primary,[1,2]]],$options['associationVersion'] ?? 0,$options['associationFlags'] ?? 0),
        'iref'=>$options['references'] ?? '',
    ];
    $children = $options['children'] ?? implode('',array_map(fn($key)=>$pieces[$key],$options['order'] ?? ['pitm','iinf','iprp','iref']));
    $fileType = avifBox('ftyp',($options['major'] ?? 'avif').($options['minor'] ?? "\0\0\0\0").($options['compatible'] ?? 'mif1'),$options['ftypMode'] ?? 0);
    return ($options['before'] ?? '').$fileType.($options['afterType'] ?? '').avifFull('meta',$children,$options['metaVersion'] ?? 0,0,$options['metaMode'] ?? 0).($options['trailing'] ?? '');
}

$samples = [];
function avifSample(string $name, string $content, ?bool $expected = null, bool $allPrefixes = true): void {
    global $samples;
    $size = @getimagesizefromstring($content);
    if ($expected !== null && (bool)$size !== $expected) throw new \RuntimeException('Unexpected pinned AVIF sample '.$name);
    $length = strlen($content);
    $prefixes = !$allPrefixes ? [$length] : ($length <= 512 ? range(0,$length) : array_values(array_unique([0,4,8,12,20,32,64,128,256,$length-2,$length-1,$length])));
    $results = [];
    foreach ($prefixes as $prefixLength) {
        if ($prefixLength > $length) continue;
        $observed = @getimagesizefromstring(substr($content,0,$prefixLength));
        $results[] = [$prefixLength,$observed ? $observed[0] : null,$observed ? $observed[1] : null];
    }
    $path = $GLOBALS['argv'][1].'/avif-sample.bin'; file_put_contents($path,$content);
    $upload = new UploadedFile($path,'image.avif',null,UPLOAD_ERR_OK,true);
    $translator = new Translator(new ArrayLoader,'en');
    $dimensions = new RecordingValidator($translator,['x'=>$upload],['x'=>'dimensions:width=31,height=17']);
    $image = new RecordingValidator($translator,['x'=>$upload],['x'=>'file|image|dimensions:width=31,height=17']);
    $samples[] = ['name'=>$name,'content'=>base64_encode($content),'width'=>$size ? $size[0] : null,'height'=>$size ? $size[1] : null,
        'results'=>$results,'validDimensions'=>$dimensions->passes(),'validImage'=>$image->passes()];
}

// Owned 31x17 two-color images encoded once with PHP GD imageavif(quality:80,speed:6).
// The alpha sample uses transparency 90 outside an opaque central rectangle.
avifSample('owned-encoded-opaque',base64_decode('AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUIAAADrbWV0YQAAAAAAAAAhaGRscgAAAAAAAAAAcGljdAAAAAAAAAAAAAAAAAAAAAAOcGl0bQAAAAAAAQAAAB5pbG9jAAAAAEQAAAEAAQAAAAEAAAETAAAAbgAAAChpaW5mAAAAAAABAAAAGmluZmUCAAAAAAEAAGF2MDFDb2xvcgAAAABqaXBycAAAAEtpcGNvAAAAFGlzcGUAAAAAAAAAHwAAABEAAAAQcGl4aQAAAAADCAgIAAAADGF2MUOBAAwAAAAAE2NvbHJuY2x4AAEADQABgAAAABdpcG1hAAAAAAAAAAEAAQQBAoMEAAAAdm1kYXQSAAoJGBE9BogIaAwgMl9E0enpmkBBBBeEAAAAzQ3KDUV99x458hrZtZOHSBELRmcLn4N4Dl62bbqRqGxBOK4Jvo0fyTqYGJwFIihw7h/4uP9Ct7MliVKSwnfb/7xzs1XMC1n0K1xtd1Y3n6sdnQ==',true),true);
avifSample('owned-encoded-alpha',base64_decode('AAAAIGZ0eXBhdmlmAAAAAGF2aWZtaWYxbWlhZk1BMUIAAAGGbWV0YQAAAAAAAAAhaGRscgAAAAAAAAAAcGljdAAAAAAAAAAAAAAAAAAAAAAOcGl0bQAAAAAAAQAAACxpbG9jAAAAAEQAAAIAAQAAAAEAAAHOAAAAbgACAAAAAQAAAa4AAAAgAAAAQmlpbmYAAAAAAAIAAAAaaW5mZQIAAAAAAQAAYXYwMUNvbG9yAAAAABppbmZlAgAAAAACAABhdjAxQWxwaGEAAAAAGmlyZWYAAAAAAAAADmF1eGwAAgABAAEAAADDaXBycAAAAJ1pcGNvAAAAFGlzcGUAAAAAAAAAHwAAABEAAAAQcGl4aQAAAAADCAgIAAAADGF2MUOBAAwAAAAAE2NvbHJuY2x4AAEADQABgAAAAA5waXhpAAAAAAEIAAAADGF2MUOBABwAAAAAOGF1eEMAAAAAdXJuOm1wZWc6bXBlZ0I6Y2ljcDpzeXN0ZW1zOmF1eGlsaWFyeTphbHBoYQAAAAAeaXBtYQAAAAAAAAACAAEEAQKDBAACBAEFhgcAAACWbWRhdBIACgUYET0GFTIVRNACCFDIDH+Q+fJ/afdvSgABuniNEgAKCRgRPQaICGgMIDJfRNHp6ZpAQQQXhAAAAM0Nyg1FffceOfIa2bWTh0gRC0ZnC5+DeA5etm26kahsQTiuCb6NH8k6mBicBSIocO4f+Lj/QrezJYlSksJ32/+8c7NVzAtZ9CtcbXdWN5+rHZ0=',true),true);
avifSample('primary-image',avifImage(),true);
avifSample('sequence-brand',avifImage(['major'=>'avis']),true);
avifSample('compatible-brand',avifImage(['major'=>'mif1','compatible'=>'heicavif']),true);
avifSample('minor-is-not-a-brand',avifImage(['major'=>'mif1','minor'=>'avif','compatible'=>'heic']),false);
avifSample('non-avif-brand',avifImage(['major'=>'heic','compatible'=>'mif1']),false);
avifSample('brand-not-first-box',avifImage(['before'=>avifBox('free','')]),false);
avifSample('free-before-meta',avifImage(['afterType'=>avifBox('free','owned bytes')]),true);
avifSample('extended-file-type-size',avifImage(['ftypMode'=>1]),true);
avifSample('extended-meta-size',avifImage(['metaMode'=>1]),true);
avifSample('open-top-meta-size',avifImage(['metaMode'=>2]),true);
avifSample('unsupported-meta-version',avifImage(['metaVersion'=>1]),false);
avifSample('first-size-is-not-primary',avifImage(['properties'=>[avifSize(640,480),avifSize(),avifCodec()],'links'=>[[1,[2,3]]]]),true);
avifSample('essential-associations',avifImage(['links'=>[[1,[129,130]]]]),true);
avifSample('wide-associations',avifImage(['associationFlags'=>1,'links'=>[[1,[32769,32770]]]]),true);
avifSample('primary-id-zero',avifImage(['primary'=>0]),true);
avifSample('primary-id-255',avifImage(['primary'=>255,'primaryVersion'=>1,'associationVersion'=>1]),true);
avifSample('primary-id-256',avifImage(['primary'=>256,'primaryVersion'=>1,'associationVersion'=>1]),false);
avifSample('unsupported-primary-version',avifImage(['primaryVersion'=>2]),false);
avifSample('unsupported-association-version',avifImage(['associationVersion'=>2]),false);
avifSample('unassociated-channel-property',avifImage(['links'=>[[1,[1]],[2,[2]]]]),false);
avifSample('unassociated-dimension-property',avifImage(['links'=>[[1,[2]],[2,[1]]]]),false);
avifSample('null-property-indices',avifImage(['links'=>[[1,[0,1,0,2]]]]),true);
avifSample('unsupported-size-version',avifImage(['properties'=>[avifSize(31,17,1),avifCodec()]]),false);
avifSample('zero-width',avifImage(['properties'=>[avifSize(0,17),avifCodec()]]),false);
avifSample('unused-zero-size',avifImage(['properties'=>[avifSize(),avifCodec(),avifSize(0,0)]]),false);
avifSample('unsigned-size-limit',avifImage(['properties'=>[avifSize(4294967295,17),avifCodec()]]),true);
foreach ([0,16,64,80,96,112,32,48] as $flags) avifSample('codec-flags-'.$flags,avifImage(['properties'=>[avifSize(),avifCodec($flags)]]),($flags&32)===0 || ($flags&64)!==0);
foreach ([1,3,33,34,0] as $channels) avifSample('pixel-channels-'.$channels,avifImage(['properties'=>[avifSize(),avifFull('pixi',chr($channels).str_repeat(chr(8),$channels))]]),$channels>0 && $channels<=33);
avifSample('pixel-depth-zero',avifImage(['properties'=>[avifSize(),avifFull('pixi',"\x03\0\0\0")]]),false);
avifSample('pixel-depth-mismatch',avifImage(['properties'=>[avifSize(),avifFull('pixi',"\x03\x08\x0a\x08")]]),false);
avifSample('no-channel-property',avifImage(['properties'=>[avifSize()],'links'=>[[1,[1]]]]),false);
avifSample('no-information-box',avifImage(['order'=>['pitm','iprp']]),false);
avifSample('information-too-late',avifImage(['order'=>['pitm','iprp','iinf']]),false);
avifSample('primary-too-late',avifImage(['order'=>['iinf','iprp','pitm']]),false);
$gainmap = avifFull('auxC',str_pad("urn:com:photo:aux:hdrgainmap\0",29,"\0"));
$alpha = avifFull('auxC',str_pad("urn:mpeg:mpegB:cicp:systems:auxiliary:alpha\0",44,"\0"));
avifSample('alpha-property',avifImage(['properties'=>[avifSize(),avifCodec(),$alpha]]),true);
avifSample('gainmap-allows-early-features',avifImage(['properties'=>[avifSize(),avifCodec(),$gainmap],'links'=>[[1,[1,2]],[2,[3]]],'order'=>['pitm','iprp']]),true);
avifSample('unassociated-gainmap-is-insufficient',avifImage(['properties'=>[avifSize(),avifCodec(),$gainmap],'order'=>['pitm','iprp']]),false);
avifSample('alpha-still-needs-information',avifImage(['properties'=>[avifSize(),avifCodec(),$alpha],'order'=>['pitm','iprp']]),false);
$tileProperties = [avifSize(),avifCodec()];
avifSample('tile-inherits-channel-data',avifImage(['properties'=>$tileProperties,'links'=>[[1,[1]],[2,[2]]],'references'=>avifReferences([[1,[2]]])]),true);
avifSample('tile-references-before-properties',avifImage(['properties'=>$tileProperties,'links'=>[[1,[1]],[2,[2]]],'references'=>avifReferences([[1,[2]]]),'order'=>['pitm','iinf','iref','iprp']]),true);
avifSample('tile-depth-three',avifImage(['links'=>[[1,[1]],[4,[2]]],'references'=>avifReferences([[1,[2]],[2,[3]],[3,[4]]])]),true);
avifSample('tile-depth-four',avifImage(['links'=>[[1,[1]],[5,[2]]],'references'=>avifReferences([[1,[2]],[2,[3]],[3,[4]],[4,[5]]])]),false);
avifSample('tile-cycle',avifImage(['links'=>[[1,[1]],[2,[2]]],'references'=>avifReferences([[1,[1]]])]),false);
avifSample('tile-limit-sixteen',avifImage(['links'=>[[1,[1]],[17,[2]]],'references'=>avifReferences([[1,range(2,17)]])]),true);
avifSample('tile-limit-seventeen',avifImage(['links'=>[[1,[1]],[18,[2]]],'references'=>avifReferences([[1,range(2,18)]])]),false);
$toneInfo = avifFull('iinf',pack('n',1).avifFull('infe',pack('nn',9,0).'tmap' . "\0",2));
avifSample('tone-map-needs-references',avifImage(['info'=>$toneInfo]),false);
avifSample('tone-map-gainmap-reference',avifImage(['info'=>$toneInfo,'references'=>avifReferences([[9,[1,2]]])]),true);
avifSample('tone-map-references-first',avifImage(['info'=>$toneInfo,'references'=>avifReferences([[9,[1,2]]]),'order'=>['pitm','iinf','iref','iprp']]),true);
avifSample('tone-map-empty-references-too-late',avifImage(['info'=>$toneInfo,'references'=>avifReferences([])]),false);
avifSample('tone-map-empty-references-before-properties',avifImage(['info'=>$toneInfo,'references'=>avifReferences([]),'order'=>['pitm','iinf','iref','iprp']]),true);
avifSample('dimension-property-limit-eight',avifImage(['properties'=>array_merge(array_fill(0,8,avifSize()),[avifCodec()]),'links'=>[[1,[8,9]]]]),true);
avifSample('dimension-property-limit-nine',avifImage(['properties'=>array_merge(array_fill(0,9,avifSize()),[avifCodec()]),'links'=>[[1,[9,10]]]]),false);
avifSample('channel-property-limit-eight',avifImage(['properties'=>array_merge(array_fill(0,8,avifCodec()),[avifSize()]),'links'=>[[1,[8,9]]]]),true);
avifSample('channel-property-limit-nine',avifImage(['properties'=>array_merge(array_fill(0,9,avifCodec()),[avifSize()]),'links'=>[[1,[9,10]]]]),false);
avifSample('association-limit-thirty-two',avifImage(['links'=>[[1,array_merge(array_fill(0,30,0),[1,2])]]]),true);
avifSample('association-limit-thirty-three',avifImage(['links'=>[[1,array_merge(array_fill(0,31,0),[1,2])]]]),false);
avifSample('property-index-255',avifImage(['properties'=>array_merge([avifCodec()],array_fill(0,253,avifBox('free','')),[avifSize()]),'associationFlags'=>1,'links'=>[[1,[1,255]]]]),true);
avifSample('property-index-256',avifImage(['properties'=>array_merge([avifCodec()],array_fill(0,254,avifBox('free','')),[avifSize()]),'associationFlags'=>1,'links'=>[[1,[1,256]]]]),false);
avifSample('box-budget-under-limit',avifImage(['afterType'=>str_repeat(avifBox('free',''),4080)]),true);
avifSample('box-budget-exhausted',avifImage(['afterType'=>str_repeat(avifBox('free',''),4095)]),false);
avifSample('nested-open-size-is-invalid',avifImage(['properties'=>[avifBox('ispe',"\0\0\0\0".pack('NN',31,17),2),avifCodec()]]),false);
avifSample('trailing-invalid-box-after-features',avifImage(['trailing'=>"\0\0\0\x01bad!"]),true);
avifSample('last-searchable-compatible-brand',avifImage(['major'=>'mif1','compatible'=>str_repeat('mif1',31).'avif']),true);
avifSample('compatible-brand-beyond-budget',avifImage(['major'=>'mif1','compatible'=>str_repeat('mif1',32).'avif']),false);
avifSample('oversized-extended-meta',avifBox('ftyp','avif'."\0\0\0\0".'mif1').pack('Na4NN',1,'meta',1,0).str_repeat("\0",32),false);
$xbmTail = "\n#define owned_width 31\n#define owned_height 17\n";
avifSample('unrecognized-brand-falls-back-to-xbm',avifBox('ftyp','mif1'."\0\0\0\0".'heic').$xbmTail,true);
avifSample('recognized-avif-does-not-fall-back-to-xbm',avifBox('ftyp','avif'."\0\0\0\0".'mif1').$xbmTail,false);
$mutationBases = [avifImage(),avifImage(['properties'=>[avifSize(640,480),avifSize(),avifCodec()],'links'=>[[1,[2,3]]]]),base64_decode($samples[0]['content'],true),base64_decode($samples[1]['content'],true)];
$state = 19483027;
$next = static function () use (&$state): int { $state = ($state*1664525+1013904223)&4294967295; return $state; };
for ($index=0;$index<512;$index++) {
    $content = $mutationBases[$index%count($mutationBases)];
    $changes = 1+$next()%3;
    for ($change=0;$change<$changes;$change++) {
        $offset = $next()%strlen($content); $content[$offset] = chr($next()%256);
    }
    avifSample('deterministic-mutation-'.$index,$content,null,false);
}
file_put_contents($argv[2],json_encode(['samples'=>$samples],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
