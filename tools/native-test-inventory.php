<?php
namespace LaravelDotnetReference;

/** Extract actual public test methods, excluding comments, string fixtures and helper classes. */
final class NativeTestInventory
{
    /** Expand exact JUnit case names using the pinned PHPUnit metadata API. */
    public static function caseNames(string $class,array $methods): array
    {
        $cases=[]; $providers=new \PHPUnit\Metadata\Api\DataProvider;
        foreach ($methods as $method) {
            $data=$providers->providedData($class,$method);
            if ($data===null) { $cases[]=$method; continue; }
            foreach (array_keys($data) as $key) $cases[]=is_int($key) ? sprintf('%s with data set #%d',$method,$key) : sprintf('%s with data set "%s"',$method,$key);
        }
        if (!$cases || count($cases)!==count(array_unique($cases))) throw new \RuntimeException('Native provider inventory contains no cases or duplicate case names.');
        sort($cases,SORT_STRING); return $cases;
    }

    public static function fromSource(string $source,string $class): array
    {
        $tokens=\PhpToken::tokenize($source,TOKEN_PARSE);
        $depth=0; $pending=false; $classDepth=null; $methods=[];
        for ($index=0;$index<count($tokens);$index++) {
            $token=$tokens[$index];
            if ($token->id===T_CLASS) {
                $next=self::next($tokens,$index+1);
                if (($tokens[$next]->id ?? null)===T_STRING && $tokens[$next]->text===$class) $pending=true;
            }
            if ($token->text==='{') {
                $depth++;
                if ($pending) { $classDepth=$depth; $pending=false; }
            } elseif ($token->text==='}') {
                if ($classDepth===$depth) $classDepth=null;
                $depth--;
            }
            if ($token->id!==T_FUNCTION || $classDepth===null || $depth!==$classDepth) continue;
            $visibility=true;
            for ($previous=$index-1;$previous>=0;$previous--) {
                $id=$tokens[$previous]->id;
                if (in_array($id,[T_WHITESPACE,T_COMMENT,T_DOC_COMMENT,T_STATIC,T_FINAL,T_ABSTRACT],true)) continue;
                $visibility=!in_array($id,[T_PRIVATE,T_PROTECTED],true); break;
            }
            $next=self::next($tokens,$index+1);
            if (($tokens[$next]->text ?? null)==='&') $next=self::next($tokens,$next+1);
            if ($visibility && ($tokens[$next]->id ?? null)===T_STRING && str_starts_with($tokens[$next]->text,'test')) $methods[]=$tokens[$next]->text;
        }
        sort($methods,SORT_STRING);
        if (!$methods) throw new \RuntimeException('The pinned native test contains no original public methods for '.$class.'.');
        return $methods;
    }

    private static function next(array $tokens,int $index): int
    {
        while (isset($tokens[$index]) && in_array($tokens[$index]->id,[T_WHITESPACE,T_COMMENT,T_DOC_COMMENT],true)) $index++;
        return $index;
    }
}
