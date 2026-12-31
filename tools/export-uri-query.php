<?php
require $argv[3];
if (PHP_VERSION !== '8.4.29') throw new RuntimeException('URI query observations require pinned PHP 8.4.29.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
if (Composer\InstalledVersions::getReference('league/uri-interfaces') !== $manifest['dependencies']['league-uri-interfaces']['commit']) throw new RuntimeException('Installed URI query package differs from pin.');
if (hash_file('sha256',(new ReflectionClass(League\Uri\QueryString::class))->getFileName()) !== hash_file('sha256',$argv[1].'/QueryString.php')) throw new RuntimeException('Installed QueryString differs from pin.');
function queryValue($value) {
    if (is_string($value)) return ['type'=>'bytes','raw'=>base64_encode($value)];
    if (is_array($value)) {
        $entries=[];
        foreach ($value as $key=>$item) $entries[]=['key'=>is_int($key) ? ['integer'=>$key] : ['raw'=>base64_encode($key)],'value'=>queryValue($item)];
        return ['type'=>'array','entries'=>$entries];
    }
    return $value;
}
$queries=['','flag','x=','x=one&x=two','x=one+x&x=two%20x','foo.bar=baz','foo%20bar=baz','foo%00bar=baz','=value','[]=value','[key]=value','a[b]=one&a[c]=two','a[]=one&a[]=two','a[][]=one&a[][]=two','a[b]tail=value','a[b][c]tail=value','a[b][=value','a[b=value','a=first&a[b]=second','a[b]=first&a=second','a[-2]=one&a[]=two','a[01]=one&a[]=two','a[9223372036854775807]=one&a[]=two','a[-9223372036854775808]=one&a[]=two','%2A=value','a.*=value','a[%2A]=value','&&x=1&&','=%FF','%FF=value','x=%FF','a[%FF]=%80','a%26b=c%3Dd','x=%2520','x=a%2Bb','x=one;z=two'];
foreach (range(0,255) as $byte) {
    $encoded=rawurlencode(chr($byte));
    $queries[]='x='.$encoded; $queries[]=$encoded.'=value'; $queries[]='a['.$encoded.']=value';
}
$cases=[];
foreach ($queries as $query) {
    $uri=Illuminate\Support\Uri::of('https://example.com/?'.$query); $data=$uri->query();
    try { $array=$data->toArray(); $cases[]=['raw'=>base64_encode($query),'value'=>base64_encode($data->value()),'decoded'=>base64_encode($data->decode()),'array'=>queryValue($array)]; }
    catch (Throwable $error) { $cases[]=['raw'=>base64_encode($query),'error'=>get_class($error),'message'=>base64_encode($error->getMessage())]; }
}
file_put_contents($argv[2],json_encode(['phpVersion'=>PHP_VERSION,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
