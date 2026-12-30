<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeUrlCases extends FilePresenceCases
{
    protected function convert($value) { return $value instanceof Stringable?['$stringable'=>(string)$value]:parent::convert($value); }
}
$methods=['testValidateUrlWithProtocols','testValidateUrlWithValidUrls','testValidateUrlWithInvalidUrls','validUrls','invalidUrls'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$body='';
foreach($methods as $method){
    if (!preg_match('/    public (?:static )?function '.$method.'\([^)]*\)\s*\{.*?(?=\n    (?:public|protected) (?:static )?function|\n    #\[|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $body.=$match[0];
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeUrls extends NativeUrlCases {'.$body.'}');
$cases=new ReplayNativeUrls;$cases->includeErrorKeys=true;$cases->messageRules=array_merge($cases->messageRules,['url']);
$cases->method='testValidateUrlWithProtocols';$cases->testValidateUrlWithProtocols();
foreach(['testValidateUrlWithValidUrls'=>'validUrls','testValidateUrlWithInvalidUrls'=>'invalidUrls'] as $method=>$provider){
    $cases->method=$method;foreach(ReplayNativeUrls::$provider() as $arguments)$cases->$method(...$arguments);
}
$originalCount=count($cases->rows);
$path=$argv[1].'/url-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'empty.txt',null,UPLOAD_ERR_OK,true);
$cases->method='nativeUrlTypes';
foreach([[],[null],[''],[' '],[false],[true],[123],[[]],[['x']],[$file],[new Stringable('https://example.com')],['https://example.com'],['foo://bar'],['https://例子.测试/path']] as $state)
    foreach(['url','url:https','url:https,foo','nullable|url','sometimes|url','bail|url|file'] as $rule){$data=[];if(count($state))$data['upload']=$state[0];$cases->matrix($data,$rule);}
$cases->method='urlProtocolPatterns';
foreach([
    ['foo://bar','url:f.*'],['http://example.com','url:https?'],['https://example.com','url:https?'],
    ['é://example.com','url:é'],['foobar://example.com','url:foo bar'],['http://example.com','url:http$'],
    ['http://example.com/path://my:file','url:http.*'],['foo://bar://example.com','url:foo://bar'],
    ['://example.com','url:'],['http://example.com','url:'],['htttp://example.com','url:h(?=ttt)tttp'],
    ['https://example.com','url:https(?!s)'],['k://example.com','url:K'],
    ['foofoo://example.com','url:(foo)\\2'],['foofoo://example.com','url:(foo)\\1']
] as [$value,$rule])$cases->matrix(['upload'=>$value],$rule);
$cases->method='urlUnicodePositions';
foreach(["\u{1C89}","\u{1E5D0}",'K','ſ','😀','𐐀','é',"\u{0301}",'١'] as $character)
    foreach(['http://'.$character,'http://'.$character.'.com','http://a.'.$character,'http://example.com/'.$character,'http://'.$character.'@example.com'] as $value)
        $cases->matrix(['upload'=>$value],'url');
foreach(['httpſ://example.com','ſſh://example.com'] as $value)$cases->matrix(['upload'=>$value],'url');
$cases->method='urlWildcardMessages';
$cases->scenario(['rows'=>[['link'=>'foo://bar'],['link'=>'http://example.com'],['link'=>$file]]],['rows.*.link'=>'url:https,foo'],
    ['rows.*.link'=>'Link :position'],['url'=>':attribute must be a configured URL.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
