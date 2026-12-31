<?php
namespace LaravelDotnetReference;
$uriIdentifierReplay=true;
require __DIR__.'/export-uri-query-interactions.php';
foreach ([\Symfony\Component\HttpFoundation\Request::class=>'Request.php',\Symfony\Component\HttpFoundation\HeaderUtils::class=>'HeaderUtils.php'] as $class=>$file)
    if (hash_file('sha256',(new \ReflectionClass($class))->getFileName()) !== $manifest['dependencies']['symfony-http-foundation']['files'][$file]) throw new \RuntimeException('Installed Symfony source differs from pin: '.$class);
class ObservedUriRequest extends \Illuminate\Http\Request {
    private function recordUrl($method,$arguments,$invoke) {
        $value=$invoke();
        $GLOBALS['events'][]=['scheme'=>$this->getScheme(),'host'=>$this->getHttpHost(),'base'=>$this->getBaseUrl(),'path'=>$this->getPathInfo(),'query'=>base64_encode($this->server->get('QUERY_STRING','')),'method'=>$method,'arguments'=>array_map(native(...),$arguments),'result'=>native($value instanceof \Illuminate\Support\Uri ? (string)$value : $value)];
        return $value;
    }
    public function fullUrl() { return $this->recordUrl('fullUrl',[],fn()=>parent::fullUrl()); }
    public function fullUrlWithQuery(array $query) { return $this->recordUrl('fullUrlWithQuery',[$query],fn()=>parent::fullUrlWithQuery($query)); }
    public function fullUrlWithoutQuery($keys) { return $this->recordUrl('fullUrlWithoutQuery',[$keys],fn()=>parent::fullUrlWithoutQuery($keys)); }
    public function fullUrlIs(...$patterns) { return $this->recordUrl('fullUrlIs',$patterns,fn()=>parent::fullUrlIs(...$patterns)); }
    public function uri() { return $this->recordUrl('uri',[],fn()=>parent::uri()); }
}
$source=str_replace('use Illuminate\\Http\\Request;', 'use LaravelDotnetReference\\ObservedUriRequest as Request;',file_get_contents($argv[1].'/HttpRequestTest.php'));
file_put_contents($argv[1].'/ReplayRequestUriTest.php',$source); require $argv[1].'/ReplayRequestUriTest.php';
$methods=['testFullUrlMethod','testFullUrlWithoutQueryMethod','testFullUrlIsMethod'];$cases=[];
foreach ($methods as $method) { $events=[];(new \Illuminate\Tests\Http\HttpRequestTest)->$method();$cases[]=['source'=>$method,'events'=>$events]; }
if ($requestQueryMutationReplay ?? false) return;
$queries=['','flag','a=1&a=2','z=last&a.b=new+value','a.b=one&a_b=two','a b=one&a_b=two','a.b=one&a[b]=two','a[b]=one&a_b=two','a[]=one&a[]=two','a[-2]=one&a[]=two','a[5]=one&a[]=two','a[0][b]=one&a[1][b]=two','a[b=one','a[b]tail=one','a[%20]=one','a[\t]=one','%00=x','a%00b=one','a=one%00two','10=ten&2=two','01=leading&1=one','a=%FF','%FF=%FE','a=hello+world','a=%zz','&&=x&&a=1','a.b=1&a_b=2&a.b=3','z=1&a_b=one&a.b=two','a_b=one&a[b]=two','a[ ]=one&a[\t]=two','a[=one','a[[b=one','a[b][c=one',"a=one\0discard&b=two",'a=é','é=😀',implode('&',array_map(fn($i)=>'k'.$i.'='.$i,range(0,1002))),'a[-9223372036854775808]=one&a[]=two','a[9223372036854775807]=one&a[]=two','1e100=one&2e99=two','9223372036854775808=one&9223372036854775807=two','1.00000000000000000001=one&1.000000000000000000001=two','%A01=one&2=two','a'.str_repeat('[x]',64).'=one'];
foreach (range(0,255) as $byte) $queries[]='a='.rawurlencode(chr($byte)).'&'.rawurlencode(chr($byte)).'=v';
foreach ($queries as $query) foreach (['/','/foo/bar/'] as $path) {
    $events=[];$request=ObservedUriRequest::create('https://EXAMPLE.com'.$path.($query===''?'':'?'.$query));$request->fullUrl();$request->uri();
    $cases[]=['source'=>'request-uri-query','events'=>$events];
}
file_put_contents($argv[2],json_encode(['originalMethods'=>$methods,'cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
