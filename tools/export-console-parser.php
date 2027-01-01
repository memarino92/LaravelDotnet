<?php
namespace LaravelDotnetReference;
require $argv[3];
if(PHP_VERSION!=='8.4.29')throw new \RuntimeException('Pinned PHP required.');
$manifest=json_decode(file_get_contents(__DIR__.'/upstream.json'),true,flags:JSON_THROW_ON_ERROR);
foreach($manifest['fixtures']['console-parser']['installedFiles']as$file=>$hash)
    if(hash_file('sha256',__DIR__.'/reference-validation/vendor/'.$file)!==$hash)throw new \RuntimeException('Pinned source changed: '.$file);
function parseSignature($source,$expression){
    try{
        [$name,$arguments,$options]=\Illuminate\Console\Parser::parse($expression);
        return ['source'=>$source,'expression'=>$expression,'name'=>$name,
            'arguments'=>array_map(fn($argument)=>['name'=>$argument->getName(),'required'=>$argument->isRequired(),'array'=>$argument->isArray(),'description'=>$argument->getDescription(),'default'=>$argument->getDefault()],$arguments),
            'options'=>array_map(fn($option)=>['name'=>$option->getName(),'shortcut'=>$option->getShortcut(),'acceptValue'=>$option->acceptValue(),'valueRequired'=>$option->isValueRequired(),'valueOptional'=>$option->isValueOptional(),'array'=>$option->isArray(),'negatable'=>$option->isNegatable(),'description'=>$option->getDescription(),'default'=>$option->getDefault()],$options),'error'=>null];
    }catch(\InvalidArgumentException|\LogicException $error){return['source'=>$source,'expression'=>$expression,'error'=>['type'=>class_basename($error),'message'=>$error->getMessage()]];}
}
$tokens=array_values(array_filter(token_get_all(file_get_contents($argv[1].'/ConsoleParserTest.php')),fn($token)=>!is_array($token)||!in_array($token[0],[T_WHITESPACE,T_COMMENT,T_DOC_COMMENT],true)));
$cases=[];$method=null;
for($index=0;$index<count($tokens);$index++){
    $token=$tokens[$index];
    if(is_array($token)&&$token[0]===T_FUNCTION&&is_array($tokens[$index+1]??null))$method=$tokens[$index+1][1];
    if(is_array($token)&&$token[0]===T_STRING&&$token[1]==='Parser'&&($tokens[$index+1][0]??null)===T_DOUBLE_COLON&&($tokens[$index+2][1]??null)==='parse'&&($tokens[$index+3]??null)==='('){
        $literal=$tokens[$index+4]??null;
        if(!is_array($literal)||$literal[0]!==T_CONSTANT_ENCAPSED_STRING)throw new \RuntimeException('Original parser input is no longer a constant literal.');
        $cases[]=parseSignature($method,eval('return '.$literal[1].';'));
    }
}
foreach([
    'unicode'=>"工具:运行 {参数? : 描述} {--o|选项=值 : 提示}",
    'unicode-space-name'=>"\u{3000}cmd {arg}",
    'unicode-comma-space'=>"cmd {arg=*one,\u{00a0}two}",
    'multiple-comma-spaces'=>'cmd {arg=*one,  two,three,} {--opt=*a, b,}',
    'greedy-default'=>'cmd {arg=left=right : description : tail} {--opt=left=right}',
    'empty-token'=>'cmd {}',
    'unclosed-token'=>'cmd {arg',
    'internal-newline'=>"cmd {ar\ng} {--ok}",
    'empty-option'=>'cmd {--}',
    'zero-option'=>'cmd {--0}',
    'extra-hyphens'=>'cmd {-----verbose}',
    'equals-trimming'=>'cmd {--=abc=}',
    'empty-array-default'=>'cmd {arg=*} {--opt=*}',
    'token-as-name'=>'{arg}',
    'leading-modifiers'=>'cmd {*arg*} {?arg?*} {?arg?}',
    'multiple-shortcuts'=>'cmd {--x|y|option=}',
    'dashed-shortcut'=>'cmd {-- -x|option}',
    'spaced-shortcut'=>'cmd {-- -|option}',
    'name-prefix-normalization'=>'cmd {--=--name=}',
    'empty-default'=>'cmd {arg= : description} {--opt= : description}',
]as$source=>$expression)$cases[]=parseSignature('policy:'.$source,$expression);
file_put_contents($argv[2],json_encode(['reference'=>'Literal Parser::parse inputs are extracted directly from the seven original ConsoleParserTest methods and replayed through the actual production parser/Symfony argument and option models, with full model observations. Additional edge vectors invoke the same native code. This exporter does not execute the original assertions; tools/test-native-framework.ps1 -Suite console-parser separately runs every original method unchanged under the pinned full PHPUnit runtime.','cases'=>$cases],JSON_PRETTY_PRINT|JSON_UNESCAPED_SLASHES|JSON_THROW_ON_ERROR)."\n");
