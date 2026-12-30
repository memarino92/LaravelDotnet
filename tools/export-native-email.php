<?php

namespace LaravelDotnetReference;

use Illuminate\Support\Stringable;
use Symfony\Component\HttpFoundation\File\UploadedFile;

require __DIR__.'/reference-validation/replay.php';
require __DIR__.'/reference-validation/file-presence.php';
class NativeEmailCases extends FilePresenceCases
{
    protected function convert($value) {
        if (is_object($value) && method_exists($value,'__toString') && !$value instanceof UploadedFile) return ['$stringable'=>(string)$value];
        if ($value instanceof \stdClass) return ['$object'=>true];
        return parent::convert($value);
    }
}
$methods=['testValidateEmail','testValidateEmailWithInternationalCharacters','testValidateEmailWithStrictCheck','testValidateEmailWithFilterCheck','testValidateEmailWithFilterUnicodeCheck'];
$source=file_get_contents($argv[1].'/ValidationValidatorTest.php');$declarations='';
foreach ($methods as $method) {
    if (!preg_match('/    public function '.preg_quote($method,'/').'\(\)\s*\{.*?(?=\n    (?:public|protected) function|\n\})/s',$source,$match)) throw new \RuntimeException('Missing pinned method '.$method);
    $declarations.=$match[0]."\n";
}
eval('namespace LaravelDotnetReference; use LaravelDotnetReference\RecordingValidator as Validator; class ReplayNativeEmail extends NativeEmailCases {'.$declarations.'}');
$cases=new ReplayNativeEmail;$cases->includeErrorKeys=true;$cases->messageRules=['email','string','required'];
foreach ($methods as $method) { $cases->method=$method;$cases->$method(); }
$originalCount=count($cases->rows);
$path=$argv[1].'/email-empty.txt';file_put_contents($path,'');$file=new UploadedFile($path,'person@example.com',null,UPLOAD_ERR_OK,true);
$cases->method='nativeEmailTypesAndGuards';
$states=[[],[null],[''],[' '],[false],[true],[0],[1],[1.25],[[]],[['a@example.com']],[new \stdClass],[$file],['plain@example.com'],['bad'],['a@localhost'],['"a"@example.com'],['exämple@example.com'],['foo@gmäil.com']];
foreach ($states as $state) foreach (['email','nullable|email','sometimes|email','bail|email|string','email:strict','email:filter','email:filter_unicode','email:rfc,filter','email:unknown'] as $rule) {
    $input=[];if(count($state))$input['upload']=$state[0];$cases->matrix($input,$rule);
}
$cases->method='nativeStringableEmail';
foreach (['',' ','bad','plain@example.com','"a"@example.com','a@localhost','exämple@example.com',"a\r@example.com",str_repeat('a',255)] as $text)
    foreach (['email','nullable|email','email:strict','email:filter','email:filter_unicode','email|string','bail|email|string'] as $rule) $cases->matrix(['upload'=>new Stringable($text)],$rule);
$cases->method='nativeEmailWildcardMessages';
$cases->scenario(['contacts'=>[['email'=>'plain@example.com'],['email'=>'bad'],['email'=>new Stringable('bad')],['email'=>$file]]],['contacts.*.email'=>'email'],['contacts.*.email'=>'Contact :position'],['email'=>':attribute must be reachable.']);
file_put_contents($argv[2],json_encode(['originalCount'=>$originalCount,'cases'=>$cases->rows],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_UNESCAPED_UNICODE|JSON_THROW_ON_ERROR)."\n");
